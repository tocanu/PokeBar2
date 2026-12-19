using System;
using System.Windows;
using System.Windows.Interop;
using WpfColor = System.Windows.Media.Color;
using Pokebar.Core.Models;
using Pokebar.DesktopPet.Interop;

namespace Pokebar.DesktopPet;

/// <summary>
/// Transparent window that renders the Pokéball during a capture sequence.
/// Exposes per-frame visual control methods (spin, scale, glow, lid, rock)
/// driven by <see cref="Capture.CaptureManager"/>.
/// </summary>
public partial class CaptureBallWindow : Window
{
    // Extra pixels added on each side of the ball so glow / drop-shadow
    // is not clipped at the window boundary.
    private const double GLOW_PADDING = 12.0;

    private readonly double _ballSizePx;
    private readonly double _windowHalf;
    private IntPtr _hwnd;

    public CaptureBallWindow(GameplayConfig config)
    {
        InitializeComponent();

        _ballSizePx = config.Capture.BallSizePx;
        var windowSize = _ballSizePx + GLOW_PADDING * 2;
        _windowHalf  = windowSize / 2.0;

        // Size the padding grid to window size, ball viewbox to ball size
        PaddingGrid.Width  = windowSize;
        PaddingGrid.Height = windowSize;
        BallViewbox.Width  = _ballSizePx;
        BallViewbox.Height = _ballSizePx;

        SourceInitialized += OnSourceInitialized;
    }

    // ── Position ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Move the ball so its visual centre lands on (<paramref name="centerX"/>,
    /// <paramref name="centerY"/>) in DIPs.
    /// </summary>
    public void UpdatePosition(double centerX, double centerY)
    {
        Left = centerX - _windowHalf;
        Top  = centerY - _windowHalf;
    }

    // ── Visual control methods (called every frame by CaptureManager) ─────────

    /// <summary>Continuous spin angle in degrees — drives the SpinRotate transform.</summary>
    public void SetSpinAngle(double degrees) => SpinRotate.Angle = degrees;

    /// <summary>
    /// Rock / tilt angle in degrees (±20°) — drives the RockRotate transform.
    /// Used during the shake phase for the left–right wobble.
    /// </summary>
    public void SetRockAngle(double degrees) => RockRotate.Angle = degrees;

    /// <summary>
    /// Uniform scale applied to the whole ball (1.0 = normal).
    /// Use scaleX ≠ scaleY for the landing squish (wide, flat) or absorb pulse.
    /// </summary>
    public void SetBallScale(double sx, double sy)
    {
        BallScale.ScaleX = sx;
        BallScale.ScaleY = sy;
    }

    /// <summary>
    /// White glow intensity [0.0–1.0] for the absorb flash.
    /// Drives the DropShadowEffect blur and opacity.
    /// </summary>
    public void SetGlow(double intensity)
    {
        GlowEffect.BlurRadius = Math.Max(0, intensity * 16.0);
        GlowEffect.Opacity    = Math.Clamp(intensity * 0.95, 0, 1);
    }

    /// <summary>
    /// Lid-open fraction [0.0 = closed … 1.0 = fully open/flat].
    /// Squishes the red top-half toward the equator to simulate the ball opening.
    /// </summary>
    public void SetLidOpen(double t)
    {
        LidScale.ScaleY = Math.Clamp(1.0 - t, 0, 1);
    }

    /// <summary>
    /// Lights the centre button gold — plays after a successful capture.
    /// </summary>
    public void SetButtonSuccess()
    {
        ButtonColorInner.Color = WpfColor.FromRgb(255, 225, 50);
        ButtonColorOuter.Color = WpfColor.FromRgb(200, 145,  0);
    }

    // ── Visibility helper ─────────────────────────────────────────────────────

    public void SetHidden(bool hidden) => Opacity = hidden ? 0 : 1;

    /// <summary>Force the window back to the top of the Z-order.</summary>
    public void EnsureTopmost()
    {
        if (_hwnd != IntPtr.Zero)
            WindowHelper.EnsureTopmost(_hwnd);
    }

    // ── Internals ─────────────────────────────────────────────────────────────

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowHelper.MakeTransparentWindow(this);
        WindowHelper.SetClickThrough(this, true);
    }
}
