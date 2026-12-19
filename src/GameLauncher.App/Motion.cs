using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using GameLauncher.Core;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;
using Windows.UI.ViewManagement;

namespace GameLauncher.App;

/// <summary>
/// The launcher's own motion, by the tokens in App.xaml: a cover tile that answers the pointer, a page that rises
/// into place, and a cover that flies between its tile and its game's page. It runs on the compositor and changes
/// transforms and opacities only, so a busy interface thread does not stall it. With "Animation effects" off in
/// Windows, every change is taken at once.
/// </summary>
static class Motion
{
    static readonly UISettings Settings = new();
    static readonly AccessibilitySettings Contrast = new();
    // The tiles that answer the pointer, and those of them not at rest: weakly, so that a tile the grid lets go of
    // is not kept by them.
    static readonly ConditionalWeakTable<GridViewItem, GridViewItem> Tracked = new(), Raised = new();
    static readonly float[] Ease = [.. Token<string>("MotionEase").Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture))];
    static readonly TimeSpan Press = Duration("MotionPress"), HoverTime = Duration("MotionHover"), Page = Duration("MotionPage"),
        Open = Duration("MotionOpen"),
        Stagger = Duration("MotionStagger"), StaggerLimit = Duration("MotionStaggerLimit"), ShimmerTime = Duration("MotionShimmer");
    static readonly Windows.UI.Color ShimmerDark = Token<Windows.UI.Color>("TileShimmerDark"),
        ShimmerLight = Token<Windows.UI.Color>("TileShimmerLight");
    static readonly float HoverScale = Number("TileHoverScale"), HoverLift = Number("TileHoverLift"),
        PressedScale = Number("TilePressedScale"), NearBlur = Number("TileShadowNearBlur"),
        FarBlur = Number("TileShadowFarBlur"), FarOffset = Number("TileShadowFarOffset"),
        ShadowDark = Number("TileShadowDark"), ShadowLight = Number("TileShadowLight"),
        GlowBlur = Number("TileGlowBlur"), GlowOffset = Number("TileGlowOffset"), GlowInset = Number("TileGlowInset"),
        GlowDark = Number("TileGlowDark"), GlowLight = Number("TileGlowLight"),
        PageOffset = Number("PageEntranceOffset"), TileOffset = Number("TileEntranceOffset");

    // When the grid's list was last loaded, and how many of its tiles have come in since. The first list is the one
    // the window opens with.
    static long _loaded = Environment.TickCount64;
    static int _arrived;

    // The compositor of the window, not of an element's own visual: an element whose Scale, Translation or
    // CenterPoint is in use refuses to hand that visual out.
    static Compositor Compositor => CompositionTarget.GetCompositorForCurrentThread();

    /// <summary>
    /// Makes a tile of the grid answer the pointer: up under the mouse or pen, down while pressed with the left
    /// button, back at rest when it leaves. Once for each tile the grid makes; the grid uses its tiles again for
    /// other games. The keyboard has a ring round the card instead, and the whole name of the game, shown while the tile
    /// has its focus.
    /// </summary>
    public static void Track(GridViewItem tile)
    {
        if (!Tracked.TryAdd(tile, tile)) return;
        tile.PointerEntered += (_, e) => { if (Hovers(e)) Hover(tile, true); };
        tile.PointerExited += (_, _) => Hover(tile, false);
        tile.PointerCanceled += (_, _) => Lift(tile, TileState.Rest);
        // The tile marks a press handled, for its selection, and keeps the pointer until it is let go: so these are
        // heard on the tile itself, handled or not.
        // A press on the tile's Play is Play's: the tile stays up under it.
        tile.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed && !OnPlay(e.OriginalSource, tile))
                Lift(tile, TileState.Down);
        }), handledEventsToo: true);
        tile.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) =>
            Lift(tile, Hovers(e) ? TileState.Up : TileState.Rest)), handledEventsToo: true);
        tile.GotFocus += (_, _) => Ring(tile, _keyed && tile.FocusState != FocusState.Pointer);
        tile.LostFocus += (_, _) => Ring(tile, false);
    }

    /// <summary>
    /// The mouse or pen comes over a tile, or leaves it: what its pointer events do, and what the benchmark's hover
    /// pass does without a pointer.
    /// </summary>
    public static void Hover(GridViewItem tile, bool over) => Lift(tile, over ? TileState.Up : TileState.Rest);

    // Whether a key, rather than a pointer, was the last thing pressed in the window: the focus the program gives a
    // tile after it (back from a game's page by Esc, say) shows the ring, as the system's own focus ring would. The first
    // tile has the keyboard from the start, and no ring until a key is pressed: it would read as a selection.
    static bool _keyed;

    /// <summary>Follows what was last pressed in the window, for the tiles' focus ring. Once, with the window's
    /// content.</summary>
    public static void Watch(UIElement root)
    {
        root.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            // Alt and the Windows key do not count: they lead out of the window, and back to a tile with a ring.
            if (_keyed || e.Key is VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows) return;
            _keyed = true;
            if (FocusManager.GetFocusedElement(root.XamlRoot) is GridViewItem tile) Ring(tile, true);
        }), handledEventsToo: true);
        root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => _keyed = false), handledEventsToo: true);
    }

    // The keyboard's ring round a tile's card: the child of the cover before its bright edge (MainWindow.xaml). A name that
    // is cut short is told whole in as many lines as it takes: the tooltip that tells it under the pointer goes at once
    // when it opens for the keyboard and the pointer rests anywhere over the window. A tile that is up makes room for it.
    static void Ring(GridViewItem tile, bool shown)
    {
        if (tile.ContentTemplateRoot is not Panel
            { Children: [Panel { Children: [.., Panel { Children: [.., TextBlock name, _] }, var ring, _] }, ..] })
        {
            Debug.Assert(false, "The tile's template has no ring, or no name.");
            return;
        }
        ring.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        var wrapping = shown ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (name.TextWrapping == wrapping) return;
        name.TextWrapping = wrapping;
        if (!Raised.TryGetValue(tile, out _)) return;
        tile.UpdateLayout();
        Lift(tile, TileState.Up);
    }

    // Whether a pointer event comes from the tile's Play, its one button.
    static bool OnPlay(object source, GridViewItem tile)
    {
        for (var element = source as DependencyObject; element is not null && element != tile; element = VisualTreeHelper.GetParent(element))
            if (element is ButtonBase) return true;
        return false;
    }

    /// <summary>Puts a tile that goes to be used for another game at rest, at once. Scrolling hands many tiles on
    /// each frame, nearly all of them at rest already: those are left alone.</summary>
    public static void Settle(GridViewItem tile)
    {
        if (Raised.TryGetValue(tile, out _)) Lift(tile, TileState.Rest, TimeSpan.Zero);
    }

    /// <summary>
    /// A tile is given a game: its strips show, its glow is black until it is lifted, and its card shimmers until a
    /// cover that fills it is decoded (MainWindow's Cover_ImageOpened and Cover_ImageFailed).
    /// </summary>
    public static void Present(GridViewItem tile, Game game)
    {
        Strips(tile, true);
        Glowing.Remove(tile);
        if (tile.ContentTemplateRoot is Panel { Children: [Panel { Children: [var place, ..] }, ..] })
            foreach (var (drop, _) in Shadows(place, tile, TileState.Rest)) drop.Color = Colors.Black;
        Shimmer(tile, game.Cover is not null && !game.CoverIsIcon);
    }

    /// <summary>A tile's strips, the name and what the pointer brings with it, shown or hidden: hidden while a cover
    /// flies back into the tile (CoverTo), and shown softly once it has landed, not at once.</summary>
    public static void Strips(GridViewItem tile, bool shown, bool softly = false)
    {
        if (tile.ContentTemplateRoot is Panel { Children: [Panel { Children: [.., var strips, _, _] }, ..] })
        {
            strips.OpacityTransition = softly && Settings.AnimationsEnabled ? new ScalarTransition { Duration = Page } : null;
            strips.Opacity = shown ? 1 : 0;
        }
        else Debug.Assert(false, "The tile's template has no strips.");
    }

    // The game whose cover has coloured a tile's glow, or is being asked for its colour: once per game a tile shows.
    static readonly ConditionalWeakTable<GridViewItem, Game> Glowing = new();

    // The far shadow of a lifted tile takes its cover's colour, kept with the cover's file (CoverTint), if the tile
    // still shows that game once it is known. A cover with no colour, or no cover, leaves the shadow black. A tile
    // torn down meanwhile, as the window closes, throws when touched: then there is nothing left to colour.
    static async void Glow(GridViewItem tile, DropShadow far)
    {
        if (tile.Content is not Game game || Glowing.TryGetValue(tile, out var glowing) && glowing == game) return;
        Glowing.AddOrUpdate(tile, game);
        if (game.Cover is not { } cover || await CoverTint.Of(cover) is not { } colour) return;
        try
        {
            if (Equals(tile.Content, game)) far.Color = colour;
        }
        catch (Exception gone) when (gone is System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
    }

    // The shimmer: one band of light that sweeps every card whose cover is still being decoded, and that runs only while
    // one shows. One brush for them all, one sprite for each tile, made the first time and kept as the tile is used
    // again. Still with animations off; none with high contrast.
    static CompositionLinearGradientBrush? _band;
    static int _shimmering;

    /// <summary>A tile's card shimmers, or no longer does.</summary>
    public static void Shimmer(GridViewItem tile, bool shown)
    {
        if (tile.ContentTemplateRoot is not Panel { Children: [Panel { Children: [_, Panel { Children: [_, var host, ..] }, ..] }, ..] })
        {
            Debug.Assert(false, "The tile's template has no shimmer host.");
            return;
        }
        shown &= !Contrast.HighContrast;
        var sprite = ElementCompositionPreview.GetElementChildVisual(host) as SpriteVisual;
        if (sprite is null)
        {
            if (!shown) return;
            sprite = Compositor.CreateSpriteVisual();
            (sprite.RelativeSizeAdjustment, sprite.Brush, sprite.IsVisible) = (Vector2.One, Band(), false);
            ElementCompositionPreview.SetElementChildVisual(host, sprite);
        }
        if (sprite.IsVisible == shown) return;
        sprite.IsVisible = shown;
        var band = Band();
        if (shown)
        {
            var colour = tile.ActualTheme == ElementTheme.Light ? ShimmerLight : ShimmerDark;
            var clear = Windows.UI.Color.FromArgb(0, colour.R, colour.G, colour.B);
            (band.ColorStops[0].Color, band.ColorStops[1].Color, band.ColorStops[2].Color) = (clear, colour, clear);
            if (_shimmering++ > 0 || !Settings.AnimationsEnabled) return;
            // Across the card from beyond its left edge to beyond its right, then a rest before the next sweep.
            foreach (var (property, from) in new[] { ("StartPoint", -1f), ("EndPoint", 0f) })
            {
                var sweep = Compositor.CreateVector2KeyFrameAnimation();
                sweep.InsertKeyFrame(0, new Vector2(from, 0));
                sweep.InsertKeyFrame(0.75f, new Vector2(from + 2, 0), Curve());
                sweep.InsertKeyFrame(1, new Vector2(from + 2, 0));
                (sweep.Duration, sweep.IterationBehavior) = (ShimmerTime, AnimationIterationBehavior.Forever);
                band.StartAnimation(property, sweep);
            }
        }
        else if (--_shimmering == 0)
        {
            band.StopAnimation("StartPoint");
            band.StopAnimation("EndPoint");
        }
    }

    // The band, a fifth of a card wide either side of its middle; still, it lies softly across the whole card.
    static CompositionLinearGradientBrush Band()
    {
        if (_band is not null) return _band;
        _band = Compositor.CreateLinearGradientBrush();
        foreach (var offset in new[] { 0.3f, 0.5f, 0.7f })
            _band.ColorStops.Add(Compositor.CreateColorGradientStop(offset, Colors.Transparent));
        (_band.StartPoint, _band.EndPoint) = (new Vector2(-1, 0), new Vector2(2, 0));
        return _band;
    }

    /// <summary>A page shown in place of another rises a little way into place as it fades in.</summary>
    public static void Enter(UIElement page)
    {
        if (!Settings.AnimationsEnabled) return;
        var rise = Compositor.CreateVector3KeyFrameAnimation();
        rise.InsertKeyFrame(0, new Vector3(0, PageOffset, 0));
        rise.InsertKeyFrame(1, Vector3.Zero, Curve());
        Start(page, rise, "Translation", Page);
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, Curve());
        Start(page, fade, "Opacity", Page);
    }

    /// <summary>Something new on a page, as a game's hero art once it is found, fades in.</summary>
    public static void Appear(UIElement element)
    {
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, Curve());
        Start(element, fade, "Opacity", Page);
    }

    /// <summary>
    /// What gives way to something that appears (Appear) fades out as it comes in: the fallback picture under a game's
    /// hero art. Shown again, it is there at once.
    /// </summary>
    public static void GiveWay(UIElement element, bool away) =>
        Start(element, To(away ? 0f : 1f), "Opacity", away ? Page : TimeSpan.Zero);

    /// <summary>
    /// The far shadow of a raised tile, at the strength it has when the tile is up, under the game page's cover: the
    /// one element of the page that stands above its layer. Made in the shadow's place, a panel behind the cover; its
    /// strength follows the theme of the owner. When the page opens it fades in once the cover has landed: before
    /// that it would lie where no cover is yet. It comes evenly and slowly: by the launcher's curve, which starts at
    /// full speed, it was there at once. None with high contrast.
    /// </summary>
    public static void Raise(UIElement place, FrameworkElement owner, bool opening)
    {
        var caster = ElementCompositionPreview.GetElementChildVisual(place) as SpriteVisual;
        if (Contrast.HighContrast)
        {
            if (caster is not null) ElementCompositionPreview.SetElementChildVisual(place, null);
            return;
        }
        if (caster is null) ElementCompositionPreview.SetElementChildVisual(place, caster = Caster(FarBlur, FarOffset));
        var strength = owner.ActualTheme == ElementTheme.Light ? ShadowLight : ShadowDark;
        var appear = Compositor.CreateScalarKeyFrameAnimation();
        if (opening) appear.InsertKeyFrame(0, 0);
        appear.InsertKeyFrame(1, strength, opening ? Compositor.CreateLinearEasingFunction() : Curve());
        if (opening && Settings.AnimationsEnabled)
            (appear.DelayTime, appear.DelayBehavior) = (Open, AnimationDelayBehavior.SetInitialValueBeforeDelay);
        caster.Shadow.StartAnimation("Opacity", Timed(appear, opening ? Open : TimeSpan.Zero));
    }

    /// <summary>The grid has been given a new list: the tiles it shows first rise into place.</summary>
    public static void ListLoaded() => (_loaded, _arrived) = (Environment.TickCount64, 0);

    /// <summary>
    /// A tile of a list that has just loaded rises into place after the ones before it. Tiles that come later,
    /// as the list is scrolled or searched, are simply there.
    /// </summary>
    public static void Arrive(GridViewItem tile)
    {
        if (Environment.TickCount64 - _loaded > StaggerLimit.TotalMilliseconds || !Settings.AnimationsEnabled) return;
        var delay = Stagger * _arrived++;
        var rise = Compositor.CreateVector3KeyFrameAnimation();
        rise.InsertKeyFrame(0, new Vector3(0, TileOffset, 0));
        rise.InsertKeyFrame(1, Vector3.Zero, Curve());
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, Curve());
        foreach (var (animation, property) in new (KeyFrameAnimation, string)[] { (rise, "Translation"), (fade, "Opacity") })
        {
            // Hidden while it waits its turn.
            animation.DelayTime = delay < StaggerLimit ? delay : StaggerLimit;
            animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            Start(tile, animation, property, Page);
        }
    }

    // The key of the cover's flight, and the name of the card that flies: a tile's (see the item template in
    // MainWindow.xaml) and the game page's.
    const string Flight = "Cover", Card = "CoverCard";

    /// <summary>
    /// A game's page opens: the card of the item's tile is taken, to fly into the page (CoverTo). The tile is to be
    /// at rest. It flies straight, not the platform's own way with a rise, and takes the time of an opening.
    /// </summary>
    public static void CoverFrom(ListViewBase grid, object item)
    {
        if (!Settings.AnimationsEnabled) return;
        Configure(opening: true);
        if (grid.PrepareConnectedAnimation(Flight, item, Card) is { } flight)
            flight.Configuration = new BasicConnectedAnimationConfiguration();
    }

    /// <summary>
    /// The library gives its place to a game's page, or takes it back: it fades out under the page, which fades in to
    /// be whole as the cover lands, and it fades in again when the page closes. Called before either is shown or
    /// hidden. The fade out is the platform's own for an element that is hidden, set for this one hiding only.
    /// </summary>
    public static void Swap(UIElement library, UIElement page, bool opened)
    {
        var moves = Settings.AnimationsEnabled;
        var leave = opened && moves ? To(0f) : null;
        if (leave is not null) (leave.Target, leave.Duration) = ("Opacity", HoverTime);
        ElementCompositionPreview.SetImplicitHideAnimation(library, leave);
        // Without animations this sets the opacity all the same: a fade out leaves the library at none.
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        if (moves) fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, Curve());
        if (opened && moves) (fade.DelayTime, fade.DelayBehavior) = (Open - Page, AnimationDelayBehavior.SetInitialValueBeforeDelay);
        Start(opened ? page : library, fade, "Opacity", opened ? Page : HoverTime);
    }

    /// <summary>The page goes back to the grid: its cover is taken, to fly straight back into its tile (CoverTo).</summary>
    public static void CoverFrom(UIElement cover)
    {
        if (!Settings.AnimationsEnabled) return;
        Configure(opening: false);
        // The basic flight rather than the platform's "direct" one, which keeps its own 150 ms and curve.
        ConnectedAnimationService.GetForCurrentView().PrepareToAnimate(Flight, cover).Configuration =
            new BasicConnectedAnimationConfiguration();
    }

    /// <summary>The cover taken lands on the page's cover.</summary>
    public static void CoverTo(UIElement cover)
    {
        if (Settings.AnimationsEnabled) ConnectedAnimationService.GetForCurrentView().GetAnimation(Flight)?.TryStart(cover);
    }

    /// <summary>
    /// The cover taken lands on the item's tile: with no tile, it does not fly. A tile cut off by the edge of the grid
    /// is brought whole into view first, the least way: the flight would squeeze the cover into the part that shows.
    /// Only the card flies, so the tile's strips are hidden until it lands, or does not fly after all.
    /// </summary>
    public static async void CoverTo(ListViewBase grid, object? item)
    {
        if (!Settings.AnimationsEnabled || ConnectedAnimationService.GetForCurrentView().GetAnimation(Flight) is not { } flight) return;
        if (item is not null && grid.ContainerFromItem(item) is not null)
        {
            grid.ScrollIntoView(item);
            grid.UpdateLayout();
            if (grid.ContainerFromItem(item) is GridViewItem tile)
            {
                Strips(tile, false);
                flight.Completed += (_, _) => Strips(tile, true, softly: true);
                if (await grid.TryStartConnectedAnimationAsync(flight, item, Card)) return;
                Strips(tile, true);
            }
        }
        flight.Cancel();
    }

    // The platform's flights take the time of a page and the launcher's curve; the one that opens a page takes longer
    // and starts softly, where the launcher's curve starts at full speed.
    static void Configure(bool opening)
    {
        var service = ConnectedAnimationService.GetForCurrentView();
        (service.DefaultDuration, service.DefaultEasingFunction) = opening
            ? (Open, Compositor.CreateCubicBezierEasingFunction(new(0.2f, 0), new(0, 1)))
            : (Page, Curve());
    }

    /// <summary>
    /// Set while several games are being chosen: a tile stays at rest under the pointer then, with no Play, for a click on
    /// it checks its box.
    /// </summary>
    public static bool Still { get; set; }

    enum TileState { Rest, Up, Down }

    // A touch has no hover: a finger that lands is already pressing.
    static bool Hovers(PointerRoutedEventArgs e) => e.Pointer.PointerDeviceType != PointerDeviceType.Touch;

    // The cover of a tile is the first child of its template: a panel of the shadow's place, the card, its labels,
    // the strips (Children[^3]), the ring and the bright edge, in that order (see the item template in
    // MainWindow.xaml). The strips are the shade at rest, the shade under the pointer, the row with the time played
    // and Play, the name, and what the grid is in the order of, which is there at rest alone.
    static void Lift(GridViewItem tile, TileState state, TimeSpan? time = null)
    {
        if (tile.ContentTemplateRoot is not Panel
            {
                Children: [Panel
                {
                    Children: [var place, .., Panel { Children: [_, var shade, FrameworkElement row, FrameworkElement name, FrameworkElement order] }, _, var edge],
                } cover, ..],
            })
        {
            Debug.Assert(false, "The tile's template has no cover, strips or edge.");
            return;
        }
        var rest = state == TileState.Rest;
        if (Still && !rest) return;
        if (rest) Raised.Remove(tile);
        else Raised.AddOrUpdate(tile, tile);
        var (scale, lift, shadow, duration) = state switch
        {
            // With animations off a tile neither grows nor sinks: its glow, edge and hover strip come all the same, at once.
            TileState.Up when !Settings.AnimationsEnabled => (1f, 0f, 1f, HoverTime),
            TileState.Down when !Settings.AnimationsEnabled => (1f, 0f, 0.4f, Press),
            TileState.Up => (HoverScale, -HoverLift, 1f, HoverTime),
            TileState.Down => (PressedScale, 0f, 0.4f, Press),
            _ => (1f, 0f, 0f, HoverTime),
        };
        duration = time ?? duration;
        cover.CenterPoint = new(cover.ActualSize / 2, 0); // it grows and sinks by its middle, whatever its size
        Start(cover, To(new Vector3(scale, scale, 1)), "Scale", duration);
        Start(cover, To(new Vector3(0, lift, 0)), "Translation", duration);
        Start(edge, To(rest ? 0 : 1), "Opacity", duration);
        // The name goes up by the row's height and the room between them, and the row shows where the name was, below
        // it: the two change places, and there is one name, so no text lies on another on the way. The row does not
        // move as it shows; it is put there by a transform a click on Play goes by, set anew only for a tile whose
        // name or row has another height than the last time. At rest the row is not there for the pointer either. Where
        // there is a line under the name, the row takes the place of both, and the name has that much less to go up.
        var between = (float)name.Margin.Top;
        var under = order.Visibility == Visibility.Visible
            ? order.ActualSize.Y + (float)(order.Margin.Top + order.Margin.Bottom) : 0;
        var down = name.ActualSize.Y + between + under;
        if (!rest && row.RenderTransform is TranslateTransform put && put.Y != down) put.Y = down;
        Start(name, To(rest ? Vector3.Zero : new Vector3(0, -(row.ActualSize.Y + between - under), 0)), "Translation", duration);
        Start(order, To(rest ? 1 : 0), "Opacity", duration);
        Start(shade, To(rest ? 0 : 1), "Opacity", duration);
        Start(row, To(rest ? 0 : 1), "Opacity", duration);
        row.IsHitTestVisible = !rest;
        DropShadow? far = null;
        foreach (var (drop, strength) in Shadows(place, tile, state))
        {
            drop.StartAnimation("Opacity", Timed(To(strength * shadow), duration));
            far = drop;
        }
        if (!rest && far is not null) Glow(tile, far);
    }

    // The tile's two shadows, each with the opacity it has when the tile is up: made the first time the tile leaves
    // its rest, as a visual of their own in the shadow's place, which no XAML property touches. None with high
    // contrast.
    static IEnumerable<(DropShadow, float)> Shadows(UIElement place, FrameworkElement tile, TileState state)
    {
        if (ElementCompositionPreview.GetElementChildVisual(place) is not ContainerVisual layers)
        {
            if (state == TileState.Rest || Contrast.HighContrast) yield break;
            layers = Compositor.CreateContainerVisual();
            layers.RelativeSizeAdjustment = Vector2.One;
            layers.Children.InsertAtTop(Caster(NearBlur, 1));
            layers.Children.InsertAtTop(Caster(GlowBlur, GlowOffset, GlowInset));
            ElementCompositionPreview.SetElementChildVisual(place, layers);
        }
        var (shadow, glow) = tile.ActualTheme == ElementTheme.Light ? (ShadowLight, GlowLight) : (ShadowDark, GlowDark);
        var near = true;
        foreach (var caster in layers.Children)
        {
            yield return ((DropShadow)((SpriteVisual)caster).Shadow, near ? shadow / 2 : glow);
            near = false;
        }
    }

    // A shadow the size of its place, or smaller by the inset on every side, not showing yet.
    static SpriteVisual Caster(float blur, float offset, float inset = 0)
    {
        var drop = Compositor.CreateDropShadow();
        (drop.BlurRadius, drop.Offset, drop.Color, drop.Opacity) = (blur, new Vector3(0, offset, 0), Colors.Black, 0);
        var caster = Compositor.CreateSpriteVisual();
        (caster.RelativeSizeAdjustment, caster.Shadow) = (Vector2.One, drop);
        (caster.Size, caster.Offset) = (new Vector2(-2 * inset), new Vector3(inset, inset, 0));
        return caster;
    }

    static Vector3KeyFrameAnimation To(Vector3 value)
    {
        var animation = Compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(1, value, Curve());
        return animation;
    }

    static ScalarKeyFrameAnimation To(float value)
    {
        var animation = Compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(1, value, Curve());
        return animation;
    }

    // From wherever the property is now, so that a change midway turns back smoothly.
    static void Start(UIElement element, KeyFrameAnimation animation, string property, TimeSpan duration)
    {
        animation.Target = property;
        element.StartAnimation(Timed(animation, duration));
    }

    // A key frame animation needs a duration: "at once" is one millisecond.
    static KeyFrameAnimation Timed(KeyFrameAnimation animation, TimeSpan duration)
    {
        animation.Duration = Settings.AnimationsEnabled && duration > TimeSpan.Zero ? duration : TimeSpan.FromMilliseconds(1);
        return animation;
    }

    static CubicBezierEasingFunction Curve() =>
        Compositor.CreateCubicBezierEasingFunction(new(Ease[0], Ease[1]), new(Ease[2], Ease[3]));

    static T Token<T>(string key) => (T)Application.Current.Resources[key];

    static float Number(string key) => (float)Token<double>(key);

    static TimeSpan Duration(string key) => TimeSpan.Parse(Token<string>(key), CultureInfo.InvariantCulture);
}
