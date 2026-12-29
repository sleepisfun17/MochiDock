using System.Diagnostics;

using System.Runtime.InteropServices;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Media;

using System.Windows.Media.Animation;

using System.Windows.Threading;

using MochiDock.Core;
using MochiDock.Services;

using Point = System.Windows.Point;



namespace MochiDock.Controls;







public partial class MascotControl : System.Windows.Controls.UserControl

{

    [StructLayout(LayoutKind.Sequential)]

    private struct POINT

    {

        public int X;

        public int Y;

    }



    [DllImport("user32.dll")]

    private static extern bool GetCursorPos(out POINT lpPoint);



    public static readonly DependencyProperty MoodProperty =

        DependencyProperty.Register(

            nameof(Mood),

            typeof(MascotMood),

            typeof(MascotControl),

            new PropertyMetadata(MascotMood.Idle, (d, e) =>

            {

                if (d is MascotControl mascot && e.NewValue is MascotMood mood)

                {

                    mascot.RequestMood(mood);

                }

            }));



    public MascotMood Mood

    {

        get => (MascotMood)GetValue(MoodProperty);

        set => SetValue(MoodProperty, value);

    }



    private readonly DispatcherTimer _blinkTimer;

    private readonly DispatcherTimer _idleSleepTimer;
    private readonly DispatcherTimer _winkTimer;
    private readonly DispatcherTimer _tailSwayTimer;   // Kuro's slow tail sway, now and then (KuroTailSway)
    private readonly DispatcherTimer _habitTimer;      // the animals' and Mochi's rare idle habits (MascotHabits)
    private readonly DispatcherTimer _idleGazeTimer;   // occasional autonomous look-around when the pointer is still (MascotIdleGaze)
    private readonly DispatcherTimer _audioPulseTimer; // opt-in 20 Hz WASAPI peak meter bounce while Music plays
    private readonly MascotAudioPulse _audioPulse = new();
    private readonly DispatcherTimer _cursorWatchTimer;
    private bool _pausedWhileHidden;

    private readonly Random _random = new();



    // V-Sync smooth gaze tracking for 200Hz / 144Hz / 60Hz monitors

    private double _curX;

    private double _curY;

    private double _targetX;

    private double _targetY;

    private readonly Stopwatch _frameStopwatch = Stopwatch.StartNew();
    private readonly FrameLimiter _frames = new(MotionTokens.PerFrameUpdateRate);

    private bool _isRenderingHooked;

    private POINT _lastMousePos;

    private DateTime _lastMouseMoveTime = DateTime.Now;



    public MascotControl()

    {

        InitializeComponent();
        // The status badge stays still while the body bounces or sways (Music, a new message, Victory, the overdue shake...): it follows the
        // body's offset, negated, every frame. The badge is only a few pixels wide, and moving it by fractions of a pixel made it shimmer.
        foreach (var axis in new[] { TranslateTransform.XProperty, TranslateTransform.YProperty })
        {
            System.Windows.Data.BindingOperations.SetBinding(BadgeSteady, axis,
                new System.Windows.Data.Binding(axis.Name) { Source = BodyBounceTransform, Converter = NegateConverter.Instance });
            System.Windows.Data.BindingOperations.SetBinding(NoteSteady, axis,
                new System.Windows.Data.Binding(axis.Name) { Source = BodyBounceTransform, Converter = NegateConverter.Instance });
        }
        // The cats' back band is shown whenever the headset is (many faces switch HeadphonesLayer; one place keeps the two together).
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement))
            .AddValueChanged(HeadphonesLayer, (_, _) => HeadbandBackLayer.Visibility = HeadphonesLayer.Visibility);
        ApplyCatParts();   // the ears, the tail and (for Kuro) the light face ink, when the mascot is a cat
        if (_kind != MochiDock.Core.MascotKind.Mochi || _theme != MascotTheme.Default) ApplyMood(Mood);   // the XAML body is the grey Mochi
        BuildWind();
        Unloaded += (_, _) => { if (_spinning) EndSpin(landing: false); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && _spinning) EndSpin(landing: false);
            UpdateActivityTimers();
        };



        // Periodic blink timer (2.5 to 5.5s intervals)

        _blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };

        _blinkTimer.Tick += BlinkTimer_Tick;



        // Idle check for restful Mochi sleep mode

        _idleSleepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };

        _idleSleepTimer.Tick += IdleSleepTimer_Tick;



        // An occasional wink while he is only idling (3 to 6 minutes apart)
        _winkTimer = new DispatcherTimer { Interval = MochiWink.NextDelay(_random.NextDouble()) };
        _winkTimer.Tick += (s, e) =>
        {
            _winkTimer.Interval = MochiWink.NextDelay(_random.NextDouble());
            if (IsVisible && MochiWink.CanWink(Mood) && AnimationsEnabled) PerformWink();
        };

        // Kuro's tail sways once every 6 to 12 seconds while he rests: a one-shot animation, never a loop, so nothing renders between sways.
        _tailSwayTimer = new DispatcherTimer { Interval = KuroTailSway.NextDelay(_random.NextDouble()) };
        _tailSwayTimer.Tick += (s, e) =>
        {
            _tailSwayTimer.Interval = KuroTailSway.NextDelay(_random.NextDouble());
            if (!AnimationsEnabled || !IsVisible || _spinning || !KuroTailSway.CanSway(Mood)) return;
            if (_isCat) SwayTail();
            else if (_isPenguin) SwayScarf();   // Pengu's scarf end sways on the same calm rhythm, and his frost sparkle twinkles
        };

        // Mochi and the animals play a small habit 20 to 60 seconds apart while relaxed: one-shot animations, nothing renders between them.
        _habitTimer = new DispatcherTimer { Interval = MascotHabits.NextDelay(_random.NextDouble()) };
        _habitTimer.Tick += (s, e) =>
        {
            _habitTimer.Interval = MascotHabits.NextDelay(_random.NextDouble());
            if (AnimationsEnabled && IsVisible && !_spinning && MascotHabits.CanAct(Mood)) PerformHabit(MascotHabits.Pick(_kind, _random.NextDouble()));
        };

        // Autonomous look-around when the pointer has been still for a while: one-shot glance, never holds CompositionTarget.Rendering.
        _idleGazeTimer = new DispatcherTimer { Interval = MascotIdleGaze.NextDelay(_random.NextDouble()) };
        _idleGazeTimer.Tick += (s, e) =>
        {
            _idleGazeTimer.Interval = MascotIdleGaze.NextDelay(_random.NextDouble());
            if (!AnimationsEnabled || !IsVisible || _spinning || !MascotIdleGaze.CanLookAround(Mood)) return;
            if (DateTime.Now - _lastMouseMoveTime < MascotIdleGaze.LookAroundAfter) return;
            PerformIdleLookAround();
        };

        // Opt-in audio-reactive bounce while Music plays (~20 Hz): stopped whenever hidden, gaming, paused, or disabled.
        _audioPulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _audioPulseTimer.Tick += AudioPulseTimer_Tick;

        // Lightweight cursor-movement check when gaze has converged so CompositionTarget.Rendering stays unhooked at idle
        _cursorWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _cursorWatchTimer.Tick += CursorWatchTimer_Tick;

        Loaded += (s, e) =>

        {
            BadgeStyleChanged += OnBadgeStyleChanged;
            AccessoryChanged += OnAccessoryChanged;
            CatMouthChanged += OnCatMouthChanged;
            MotionPause.IsRunningChanged -= OnMotionPauseChanged;
            MotionPause.IsRunningChanged += OnMotionPauseChanged;
            MotionPause.IsLowResourceChanged -= OnLowResourceChanged;
            MotionPause.IsLowResourceChanged += OnLowResourceChanged;
            ApplyCatParts();
            ApplyBadge(Mood);
            ApplyLowResourceEffects();
            UpdateActivityTimers();

        };



        Unloaded += (s, e) =>

        {
            BadgeStyleChanged -= OnBadgeStyleChanged;
            AccessoryChanged -= OnAccessoryChanged;
            CatMouthChanged -= OnCatMouthChanged;
            MotionPause.IsRunningChanged -= OnMotionPauseChanged;
            MotionPause.IsLowResourceChanged -= OnLowResourceChanged;
            StopRenderingHook();

            _cursorWatchTimer.Stop();

            _blinkTimer.Stop();
            _winkTimer.Stop();
            _tailSwayTimer.Stop();
            _habitTimer.Stop();
            _idleGazeTimer.Stop();
            _audioPulseTimer.Stop();
            _audioPulse.Reset();
            _glanceTimer?.Stop();

            _idleSleepTimer.Stop();
            StopHabits();
            StopContinuousMoodAnimations();

        };

    }



    // The PC was locked or the display went off (or back): the same as being hidden and shown again.
    private void OnMotionPauseChanged(object? sender, EventArgs e)
    {
        if (!MotionPause.IsRunning && _spinning) EndSpin(landing: false);
        UpdateActivityTimers();
    }

    private void OnLowResourceChanged(object? sender, EventArgs e)
    {
        ApplyLowResourceEffects();
        UpdateActivityTimers();
    }

    /// <summary>Detaches GPU drop-shadow/glow shader effects in Low-Resource Mode (and whenever a shadow's opacity is 0).</summary>
    private void ApplyLowResourceEffects()
    {
        bool low = MotionPause.IsLowResource;
        if (low) StopCrackle();
        if (MochiBodyBorder != null) MochiBodyBorder.Effect = (!low && BodyShadow != null && BodyShadow.Opacity > 0) ? BodyShadow : null;
        if (KuroEars != null) KuroEars.Effect = (!low && EarGlow != null && EarGlow.Opacity > 0) ? EarGlow : null;
        if (TailShape != null) TailShape.Effect = (!low && TailGlow != null && TailGlow.Opacity > 0) ? TailGlow : null;
        if (PenguinWings != null) PenguinWings.Effect = (!low && PenguGlow != null && PenguGlow.Opacity > 0) ? PenguGlow : null;
        if (BodyGlow != null) BodyGlow.Effect = (!low && BodyGlowFx != null && BodyGlowFx.Opacity > 0) ? BodyGlowFx : null;
    }

    private void UpdateActivityTimers()
    {
        if (!IsLoaded || !IsVisible || !MotionPause.IsRunning)
        {
            StopRenderingHook();
            _cursorWatchTimer.Stop();
            _blinkTimer.Stop();
            _winkTimer.Stop();
            _tailSwayTimer.Stop();
            _habitTimer.Stop();
            _idleGazeTimer.Stop();
            _audioPulseTimer.Stop();
            _audioPulse.Reset();
            _glanceTimer?.Stop();
            _idleSleepTimer.Stop();
            StopHabits();
            StopContinuousMoodAnimations();
            _pausedWhileHidden = true;
            UpdateElectricCrackle();
            if (MusicNote.Visibility == Visibility.Visible) StartMusicNote();   // hidden: the note rests (still, halfway up)
            return;
        }

        _blinkTimer.Start();
        _winkTimer.Start();
        _tailSwayTimer.Start();
        _habitTimer.Start();
        _idleGazeTimer.Start();
        _idleSleepTimer.Start();
        if (_pausedWhileHidden)
        {
            _pausedWhileHidden = false;
            if (!_spinning) ApplyMood(Mood);
        }
        UpdateAudioPulseTimer();
        UpdateElectricCrackle();
        if (MusicNote.Visibility == Visibility.Visible && !_spinning) StartMusicNote();   // shown again (or just loaded): the note floats
        if (IsStill(Mood) || MotionPause.IsLowResource)
        {
            StopRenderingHook();
            _cursorWatchTimer.Stop();
            if (MotionPause.IsLowResource)
            {
                _audioPulseTimer.Stop();
                _audioPulse.Reset();
                if (FaceTransform != null) { FaceTransform.X = 0; FaceTransform.Y = 0; }
            }
        }
        else
        {
            StartRenderingHook();
        }
    }

    /// <summary>Stops all endless mood animations so a hidden mascot does zero animation work.</summary>
    private void StopContinuousMoodAnimations()
    {
        BodyBounceTransform?.BeginAnimation(TranslateTransform.XProperty, null);
        BodyBounceTransform?.BeginAnimation(TranslateTransform.YProperty, null);
        BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        FaceTransform?.BeginAnimation(TranslateTransform.XProperty, null);
        FaceTransform?.BeginAnimation(TranslateTransform.YProperty, null);
        SweatTransform?.BeginAnimation(TranslateTransform.YProperty, null);
        SweatDrop?.BeginAnimation(OpacityProperty, null);
        LeftSpiralRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        RightSpiralRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        StarA?.BeginAnimation(OpacityProperty, null);
        StarB?.BeginAnimation(OpacityProperty, null);
        StarC?.BeginAnimation(OpacityProperty, null);
        TearT?.BeginAnimation(TranslateTransform.YProperty, null);
        TearDrop?.BeginAnimation(OpacityProperty, null);
        TearRightT?.BeginAnimation(TranslateTransform.YProperty, null);
        TearDropRight?.BeginAnimation(OpacityProperty, null);
        ConfettiT?.BeginAnimation(TranslateTransform.YProperty, null);
        ConfettiGroup?.BeginAnimation(OpacityProperty, null);
        BoltOrbitRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        BoltA?.BeginAnimation(OpacityProperty, null);
        BoltB?.BeginAnimation(OpacityProperty, null);
        BoltC?.BeginAnimation(OpacityProperty, null);
        RainT?.BeginAnimation(TranslateTransform.YProperty, null);
        RainGroup?.BeginAnimation(OpacityProperty, null);
        StopMusicNote();
        StopPenguinExtras();
        StopUsagiEarWiggle();
        StopScarfSway();
        StopCrackle();
        StopPaws();
    }

    private void CursorWatchTimer_Tick(object? sender, EventArgs e)
    {
        if (!IsLoaded || !IsVisible || IsStill(Mood))
        {
            _cursorWatchTimer.Stop();
            return;
        }
        if (_isRenderingHooked)
        {
            _cursorWatchTimer.Stop();
            return;
        }
        if (GetCursorPos(out var pt) && (pt.X != _lastMousePos.X || pt.Y != _lastMousePos.Y))
        {
            _cursorWatchTimer.Stop();
            StartRenderingHook();
        }
    }

    private void StartRenderingHook()
    {
        if (!_isRenderingHooked && MotionPause.IsRunning)
        {
            _frames.Restart(_frameStopwatch.Elapsed.TotalSeconds);
            CompositionTarget.Rendering += OnCompositionRendering;
            _isRenderingHooked = true;
        }
    }

    private void StopRenderingHook()
    {
        if (_isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _isRenderingHooked = false;
        }
    }

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        if (!IsLoaded || !IsVisible || IsStill(Mood))
        {
            StopRenderingHook();
            return;
        }

        // A skipped frame changes nothing: the next update's dt covers it, and only an update decides whether the eyes have settled.
        if (!_frames.TryStep(_frameStopwatch.Elapsed.TotalSeconds, out double dt)) return;

        if (dt > 0.1) dt = 0.016;

        bool mouseMoved = false;
        try
        {
            if (GetCursorPos(out var pt))
            {
                if (pt.X != _lastMousePos.X || pt.Y != _lastMousePos.Y)
                {
                    mouseMoved = true;
                    _lastMousePos = pt;
                    _lastMouseMoveTime = DateTime.Now;
                    FaceTransform.BeginAnimation(TranslateTransform.XProperty, null);
                    FaceTransform.BeginAnimation(TranslateTransform.YProperty, null);

                    if (Mood == MascotMood.Sleeping)
                    {
                        var mascotCenter = PointToScreen(new Point(ActualWidth / 2.0, ActualHeight / 2.0));
                        double mdx = pt.X - mascotCenter.X;
                        double mdy = pt.Y - mascotCenter.Y;
                        if (Math.Sqrt(mdx * mdx + mdy * mdy) < 65)
                        {
                            RequestMood(MascotMood.Idle);
                        }
                    }
                }

                if (Mood != MascotMood.Sleeping)
                {
                    var center = PointToScreen(new Point(ActualWidth / 2.0, ActualHeight / 2.0));
                    double dx = pt.X - center.X;
                    double dy = pt.Y - center.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);

                    double maxOffset = 2.2;
                    double factor = (dist > 0) ? Math.Min(dist / 80.0, 1.0) : 0;
                    _targetX = (dist > 0) ? (dx / dist) * factor * maxOffset : 0;
                    _targetY = (dist > 0) ? (dy / dist) * factor * maxOffset : 0;
                }
                else
                {
                    _targetX = 0;
                    _targetY = 1.0;
                }
            }
        }
        catch { }

        // Exponential smoothing (Coucou math) - perfectly fluid at 60Hz, 144Hz, 200Hz, 240Hz
        double k = 1.0 - Math.Pow(0.0005, dt);
        _curX += (_targetX - _curX) * k;
        _curY += (_targetY - _curY) * k;

        if (!mouseMoved && Math.Abs(_targetX - _curX) < 0.01 && Math.Abs(_targetY - _curY) < 0.01)
        {
            _curX = _targetX;
            _curY = _targetY;
            FaceTransform.X = _curX;
            FaceTransform.Y = _curY;
            StopRenderingHook();
            _cursorWatchTimer.Start();
            return;
        }

        FaceTransform.X = _curX;
        FaceTransform.Y = _curY;
    }



    private void IdleSleepTimer_Tick(object? sender, EventArgs e)

    {

        // Nobody at the PC (no keyboard or mouse input for 10 minutes) and nothing else going on: Mochi takes a nap. Typing counts.
        if (Mood == MascotMood.Idle && MochiDock.Services.UserIdleService.IdleTime() >= MascotTriggers.AwayAfter)

        {

            RequestMood(MascotMood.Sleeping);

        }

    }



    private void BlinkTimer_Tick(object? sender, EventArgs e)

    {

        if (Mood != MascotMood.Music && Mood != MascotMood.Sleeping && !IsStill(Mood))

        {

            PerformBlink();

        }

        _blinkTimer.Interval = TimeSpan.FromMilliseconds(_random.Next(2500, 5500));

    }



    /// <summary>One eye closes for a moment (the right one).</summary>
    public void PerformWink()
    {
        var close = new DoubleAnimation(1.0, 0.08, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
        RightEyeBlinkTransform.BeginAnimation(ScaleTransform.ScaleYProperty, close);
    }

    public void PerformBlink()
    {
        if (!AnimationsEnabled) return;
        bool drowsy = MascotTriggers.IsDrowsy(MochiDock.Services.UserIdleService.IdleTime(), Mood);
        int closeMs = drowsy ? 185 : 75;
        var closeAnim = new DoubleAnimation(1.0, 0.08, TimeSpan.FromMilliseconds(closeMs))
        {
            AutoReverse = true,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };

        LeftEyeBlinkTransform.BeginAnimation(ScaleTransform.ScaleYProperty, closeAnim);
        RightEyeBlinkTransform.BeginAnimation(ScaleTransform.ScaleYProperty, closeAnim);
    }



    // The plain faces (Idle, Thinking, Notice, Music, Sleeping, Gaming, Happy): pill eyes and nothing else unless the case changes it. The faces
    // that look alike are told apart by their eyes (Thinking glances, Notice is wide-eyed, Sleeping has closed arcs) and, for Notice and
    // Sleeping, by the status badge (ApplyBadge).
    private void ApplyBaseMood(MascotMood mood)
    {
        ShowEyes(Eyes.Pill);
        HeadphonesLayer.Visibility = Visibility.Collapsed;
        SweatDrop.Visibility = Visibility.Collapsed;
        BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, null);
        switch (mood)
        {
            case MascotMood.Waiting:
                // Thinking: both pills glance up and to the side.
                LeftPillShift.X = RightPillShift.X = 1.7;
                LeftPillShift.Y = RightPillShift.Y = -1.9;
                break;
            case MascotMood.Alert:
                // A notice: wide eyes (the red "!" badge says what it is).
                ShowEyes(Eyes.Wide);
                PerformBlink();
                break;
            case MascotMood.Music:
                ShowEyes(Eyes.Happy);
                ShowHeadset(HeadsetMood.Music);
                if (_isCat) StartMusicNote();   // the cats wear no headset: a note floats up beside the head instead
                if (AnimationsEnabled)
                {
                    if (!ShouldRunAudioPulse())
                    {
                        var bounceAnim = Loop(0, -2.5, 380, easing: new SineEase { EasingMode = EasingMode.EaseInOut });
                        BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, bounceAnim);
                    }
                    // Dancing: a side sway and subtle rhythmic head-nod at half the bounce rate.
                    BodyBounceTransform.BeginAnimation(TranslateTransform.XProperty, Loop(-1.3, 1.3, 760, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    BodyTiltTransform?.BeginAnimation(RotateTransform.AngleProperty, Loop(-4.0, 4.0, 760, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    StartCheerPaws();
                }
                UpdateAudioPulseTimer();
                if (_isPenguin) { ShowPenguinChirp(true); StartPenguinWaddle(); }
                break;
            case MascotMood.Sleeping:
                ShowEyes(Eyes.Sleepy);
                // Deep relaxed sleeping breathing sway + gentle pancake slump (the "z" is the status badge)
                if (AnimationsEnabled)
                {
                    var sleepBreathing = Loop(0, 1.8, 1600, easing: new SineEase { EasingMode = EasingMode.EaseInOut });
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, sleepBreathing);
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, Loop(1.03, 1.07, 1600, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, Loop(0.95, 0.91, 1600, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                }
                break;
            case MascotMood.Focused:
                FaceTransform.X = 0;
                FaceTransform.Y = 0;
                _curX = 0;
                _curY = 0;
                _targetX = 0;
                _targetY = 0;
                break;
            case MascotMood.Happy:
                ShowEyes(Eyes.Happy);
                if (AnimationsEnabled)
                {
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(0, -2.2, TimeSpan.FromMilliseconds(260))
                        { AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, OneShot((0, 1.0), (130, 0.93), (260, 1.08), (390, 0.94), (520, 1.0)));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, OneShot((0, 1.0), (130, 1.08), (260, 0.92), (390, 1.07), (520, 1.0)));
                }
                if (_isPenguin) ShowPenguinChirp(true);
                if (_isUsagi) WiggleUsagiEars();
                break;
        }
    }

    // ---------------- Faces: angry, hot, freezing, dizzy and drained ----------------
    // Every mood first goes through ResetExtras, which hides all extra layers, stops their animations and restores the body colours,
    // so one face can never leak into the next. Animations are skipped when the system has client-area animations turned off.

    /// <summary>
    /// Raised by every Mochi (the capsule and the cards each have one) when it is clicked, before it reacts. The view model counts the
    /// clicks and may turn Mochi dizzy; the binding updates <see cref="Mood"/> synchronously, so the click handler can look at it afterwards.
    /// </summary>
    public static event Action? AnyMochiPetted;

    // Too dizzy to enjoy it: a short wobble, no heart, no purr, no happy squint.
    private void WobbleDizzy()
    {
        if (!AnimationsEnabled) return;
        var ease = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 6 };
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.08, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
    }

    private static bool IsExtraMood(MascotMood mood) =>
        mood is MascotMood.Angry or MascotMood.Hot or MascotMood.Freezing or MascotMood.Dizzy or MascotMood.Drained or MascotMood.Victory or MascotMood.Defeat or MascotMood.Worried or MascotMood.BreakTime
            or MascotMood.Excited or MascotMood.Surprised or MascotMood.Cheering or MascotMood.Praying or MascotMood.Waking or MascotMood.Bored
            or MascotMood.Electric or MascotMood.Money or MascotMood.MoneyDown or MascotMood.Sunny or MascotMood.Rainy or MascotMood.Snowy
            or MascotMood.Cloudy or MascotMood.Studying or MascotMood.Coffee
            or MascotMood.Yawning or MascotMood.Birthday or MascotMood.Meeting or MascotMood.Workout or MascotMood.Eating or MascotMood.Working or MascotMood.Proud;

    // The gaming faces keep still: the eyes do not follow the pointer and do not blink.
    private static bool IsStill(MascotMood mood) => mood is MascotMood.Focused or MascotMood.Worried or MascotMood.BreakTime or MascotMood.Waking or MascotMood.Bored or MascotMood.Studying or MascotMood.Meeting or MascotMood.Working;

    // The render harness sets the override (by reflection) to test the turn on a PC or session with Windows animations off.
    private static bool? _animationsOverride = null;   // only the harness assigns it (by reflection)
    private static bool AnimationsEnabled => (_animationsOverride ?? SystemParameters.ClientAreaAnimation) && MotionPause.IsRunning;

    internal static SolidColorBrush Ink(string hex) => new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    // The face last drawn: the spin policy compares the next face with it (a re-apply of the same face does not turn).
    private MascotMood? _appliedMood;

    private void ApplyMood(MascotMood mood)
    {
        ResetExtras();
        if (IsExtraMood(mood)) ApplyExtraMood(mood);
        else ApplyBaseMood(mood);
        if (mood == MascotMood.Focused) ApplyFocusedFace();
        ApplyBadge(mood);
        ToolTip = MochiDock.Core.MascotBadge.DescribeMood(mood, _kind);
        _appliedMood = mood;
        UpdateAccessory();
    }

    // ---- The Room's accessory ----

    private static string _currentAccessory = "";
    internal static event Action? AccessoryChanged;

    /// <summary>The accessory every mascot wears (an AccessoryCatalog id, "" for none); set by the view model from the Room's choice once unlocked.</summary>
    public static string CurrentAccessory
    {
        get => _currentAccessory;
        set
        {
            value ??= "";
            if (string.Equals(_currentAccessory, value, StringComparison.OrdinalIgnoreCase)) return;
            _currentAccessory = value;
            AccessoryChanged?.Invoke();
        }
    }

    /// <summary>An accessory for this control only (the Room's preview), instead of <see cref="CurrentAccessory"/>.</summary>
    public string? AccessoryOverride { get; set; }

    private void OnAccessoryChanged() => UpdateAccessory();

    /// <summary>
    /// Shows the chosen accessory at the side of the head: beside the left ear for the cats (their badge sits between the ears),
    /// otherwise on the upper left of the head. Hidden while the face wears its own headwear: the party hat, a headset or the icicles.
    /// </summary>
    private void UpdateAccessory()
    {
        if (AccessoryLayer == null) return;
        string id = AccessoryOverride ?? CurrentAccessory;
        var items = new (string Id, UIElement Element)[]
        {
            (MochiDock.Core.AccessoryCatalog.Bow, AccessoryBow), (MochiDock.Core.AccessoryCatalog.Flower, AccessoryFlower),
            (MochiDock.Core.AccessoryCatalog.Beanie, AccessoryBeanie), (MochiDock.Core.AccessoryCatalog.Crown, AccessoryCrown),
        };
        bool any = false;
        foreach (var (itemId, element) in items)
        {
            bool on = string.Equals(itemId, id, StringComparison.OrdinalIgnoreCase);
            element.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            any |= on;
        }
        bool hatFace = PartyHat.Visibility == Visibility.Visible || HeadphonesLayer.Visibility == Visibility.Visible || IcicleGroup.Visibility == Visibility.Visible;
        AccessoryLayer.Visibility = any && !hatFace ? Visibility.Visible : Visibility.Collapsed;
        (AccessoryPos.X, AccessoryPos.Y) = _isCat ? (6.2, 0.8) : (8.5, 1.0);
    }

    /// <summary>Off in the render harnesses, which draw faces without running animations; on in the app.</summary>
    public static bool SpinEnabled { get; set; } = true;
    /// <summary>When true, mood changes use a calm soft bounce instead of the 3-turn whirlwind spin.</summary>
    public static bool CalmTransitions { get; set; } = false;
    /// <summary>Opt-in: drive Music mood bounce from <see cref="AudioPeakReader"/> while visible and not gaming.</summary>
    public static bool AudioReactiveMusic { get; set; } = false;
    /// <summary>Supplies the current output peak level (0..1), or null when unavailable. Wired by MainViewModel.</summary>
    public static Func<float?>? AudioPeakReader { get; set; }

    private bool ShouldRunAudioPulse() =>
        AudioReactiveMusic && AnimationsEnabled && !MotionPause.IsLowResource && IsLoaded && IsVisible && !_spinning && Mood == MascotMood.Music && AudioPeakReader != null;

    private void UpdateAudioPulseTimer()
    {
        if (_audioPulseTimer == null) return;
        if (ShouldRunAudioPulse())
        {
            if (!_audioPulseTimer.IsEnabled)
            {
                BodyBounceTransform?.BeginAnimation(TranslateTransform.YProperty, null);
                _audioPulse.Reset();
                _audioPulseTimer.Start();
            }
        }
        else if (_audioPulseTimer.IsEnabled)
        {
            _audioPulseTimer.Stop();
            _audioPulse.Reset();
            if (BodyBounceTransform != null) BodyBounceTransform.Y = 0;
            if (BodyScaleTransform != null) { BodyScaleTransform.ScaleX = 1; BodyScaleTransform.ScaleY = 1; }
        }
    }

    private void AudioPulseTimer_Tick(object? sender, EventArgs e)
    {
        if (!ShouldRunAudioPulse())
        {
            UpdateAudioPulseTimer();
            return;
        }
        float? peak = null;
        try { peak = AudioPeakReader?.Invoke(); } catch { }
        var frame = _audioPulse.Step(peak ?? 0);
        BodyBounceTransform.Y = frame.OffsetY;
        BodyScaleTransform.ScaleX = frame.ScaleX;
        BodyScaleTransform.ScaleY = frame.ScaleY;
    }

    private bool _spinning;
    private bool _swapped;
    private MascotMood _pendingMood;
    private static readonly TimeSpan TurnDuration = TimeSpan.FromMilliseconds(600);   // quick enough not to hold up a tab change

    // The spin's angle (0 to MascotTurn.TotalDegrees, three turns); every frame redraws Mochi from it (MascotTurn).
    private static readonly DependencyProperty SpinAngleProperty = DependencyProperty.Register(
        "SpinAngle", typeof(double), typeof(MascotControl), new PropertyMetadata(0.0, (d, e) => ((MascotControl)d).OnSpinAngle((double)e.NewValue)));

    /// <summary>
    /// Shows a new face: with a fast spin round the vertical axis (four turns in about a second, inside a whirlwind, the new face coming
    /// round for the last turn and a half) when <see cref="MascotSpinPolicy"/> says so and animations are on, otherwise at once. A face
    /// asked for during a spin is the one that comes round.
    /// </summary>
    private void RequestMood(MascotMood mood)
    {
        if (_spinning) { _pendingMood = mood; return; }
        var previous = _appliedMood;
        if (SpinEnabled && !DisableSpin && !CalmTransitions && AnimationsEnabled && IsLoaded && IsVisible && MascotSpinPolicy.ShouldSpin(previous, mood))
        {
            Spin(mood);
        }
        else
        {
            ApplyMood(mood);
            if (previous is { } prev && prev != mood && AnimationsEnabled && IsLoaded && IsVisible && !IsStill(mood) && MascotSpinPolicy.ShouldSpin(prev, mood))
                SoftSettle();
        }
        if (IsLoaded && IsVisible)
        {
            if (IsStill(mood)) { StopRenderingHook(); _cursorWatchTimer.Stop(); }
            else { StartRenderingHook(); }
        }
    }

    /// <summary>Gentle micro-squash when a face changes without the whirlwind spin.</summary>
    private void SoftSettle()
    {
        if (!AnimationsEnabled || !IsVisible || BodyScaleTransform == null) return;
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.06, 1.0, MotionTokens.EnterDuration) { EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop });
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.94, 1.0, MotionTokens.EnterDuration) { EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop });
    }

    private void Spin(MascotMood mood)
    {
        _spinning = true;
        _swapped = false;
        _pendingMood = mood;
        StartWind();
        // Slow start, very fast middle, soft landing.
        var turn = new DoubleAnimation(0, MascotTurn.TotalDegrees, TurnDuration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop };
        turn.Completed += (_, _) => { if (_spinning) EndSpin(landing: true); };
        BeginAnimation(SpinAngleProperty, turn);
    }

    // One frame of the spin: the body narrows but never goes flat, the face rides round and hides on his back (and fades a little at
    // full speed, a soft strobe instead of a flash), the shading moves, and the accessories fade out at the start and back in at the
    // end (hats do not tumble with him). The new face goes on at his back in the third turn.
    private void OnSpinAngle(double angle)
    {
        ApplyTurnFrame(MascotTurn.At(angle), MascotTurn.SpinBlur(angle));
        double t = angle / MascotTurn.TotalDegrees;
        if (WindFront.Visibility == Visibility.Visible) UpdateWind(t);
        ExtrasLayer.Opacity = t < 0.1 ? 1 - t / 0.1 : t > 0.9 ? (t - 0.9) / 0.1 : 0;
        if (_spinning && !_swapped && angle >= MascotTurn.FaceSwapAt)
        {
            _swapped = true;
            ApplyPendingKind();   // a mascot change: the new mascot comes round at his back, like a new face
            ApplyMood(_pendingMood);
        }
    }

    private void ApplyTurnFrame(MascotTurnFrame f, double blur = 0)
    {
        FlipScaleTransform.ScaleX = f.BodyScaleX;
        FlipScaleTransform.ScaleY = f.BodyScaleY;
        FaceTurnScale.ScaleX = f.FaceScaleX;
        FaceTurnShift.X = f.FaceShiftX;
        FaceLayer.Opacity = f.FaceOpacity * (1 - 0.55 * blur);
        MochiBodyGradient.StartPoint = new Point(0.3 + f.ShadeShift, 0);
        MochiBodyGradient.EndPoint = new Point(0.7 + f.ShadeShift, 1);
    }

    /// <summary>Ends a spin: Mochi faces front with the latest face; after a normal landing the wind settles and he gives a little squash.</summary>
    private void EndSpin(bool landing)
    {
        _spinning = false;
        BeginAnimation(SpinAngleProperty, null);
        ApplyTurnFrame(MascotTurn.At(0));
        ExtrasLayer.Opacity = 1;
        bool kindPending = _pendingKind != null;
        ApplyPendingKind();   // a spin cut short (hidden, unloaded) still ends on the chosen mascot
        if (!_swapped || kindPending || _appliedMood != _pendingMood) ApplyMood(_pendingMood);
        StopWind(fade: landing && AnimationsEnabled);
        if (landing) WobbleDizzy();
    }

    // ---- The whirlwind: anime brush strokes ----
    // Three rings stacked like a small tornado that opens upward (a small flat one at his feet, a tilted one at his middle, the
    // biggest round his head, tilted the other way), each made of tapered, glowing brush strokes orbiting him. Every frame the strokes
    // are drawn on their ellipse in screen space (so they stay fat where they pass in front, unlike a flattened circle), split into the
    // part behind him (WindBack: thinner, dimmer) and the part in front (WindFront: thicker), and moved round by the spin's own eased
    // progress, so the wind races in the fast middle. A curl sweeps in at the top left. Colours follow the theme: a silver-white core
    // with a champagne-gold glow on Default, a cream core with a matcha-green glow (and leaf-green inner strands) on Matcha.
    private sealed record WindRing(double CenterY, double RadiusX, double RadiusY, double Tilt, double Turns);

    private static readonly WindRing[] WindRings =
    {
        new(21.9, 11.5, 2.4, 0, 4),        // at his feet: smallest and flattest, fastest
        new(13.6, 14.0, 3.6, -8, -3),      // at his middle, turning the other way: the twist
        new(4.6, 15.6, 4.4, 11, 2.5),      // round his head: biggest, tilted the other way
    };

    // Strands of one ring: where they start on the ring (degrees), how far they run, the distance from the ring, their greatest width,
    // and whether they take the second (inner) colour. Wisps are the hair-thin flicks off the outer edge.
    private sealed record WindStrand(double Start, double Span, double Offset, double Width, bool Inner, bool Wisp);

    private static readonly WindStrand[] WindStrands =
    {
        new(0, 220, 0, 1.8, false, false),
        new(30, 160, -1.1, 1.1, true, false),
        new(215, 120, 0.8, 1.0, false, false),
        new(15, 26, 1.2, 0.45, false, true),
        new(150, 20, 1.4, 0.45, false, true),
        new(262, 24, 1.1, 0.45, false, true),
    };

    // One strand's four shapes: its glow and core, behind him and in front of him.
    private sealed record WindStroke(WindRing Ring, WindStrand Strand, System.Windows.Shapes.Path BackGlow, System.Windows.Shapes.Path BackCore,
        System.Windows.Shapes.Path FrontGlow, System.Windows.Shapes.Path FrontCore);

    private readonly List<WindStroke> _windStrokes = new();
    private readonly List<System.Windows.Shapes.Path> _windCurl = new();
    private RotateTransform? _curlSwing;
    private const double WindGlowScale = 2.4;

    private void BuildWind()
    {
        System.Windows.Shapes.Path Shape(bool glow) => new() { IsHitTestVisible = false, Effect = glow ? new System.Windows.Media.Effects.BlurEffect { Radius = 1.8 } : null };
        foreach (var ring in WindRings)
            foreach (var strand in WindStrands)
            {
                var stroke = new WindStroke(ring, strand, Shape(!strand.Wisp), Shape(false), Shape(!strand.Wisp), Shape(false));
                if (!strand.Wisp) { WindBack.Children.Add(stroke.BackGlow); WindFront.Children.Insert(0, stroke.FrontGlow); }
                WindBack.Children.Add(stroke.BackCore);
                WindFront.Children.Insert(strand.Wisp ? 0 : 1, stroke.FrontCore);
                _windStrokes.Add(stroke);
            }
        // The curl: a hooked stroke sweeping in round the top left of his head (in front).
        _curlSwing = new RotateTransform(0, 7, 0);
        var curl = new Canvas { IsHitTestVisible = false, RenderTransform = _curlSwing };
        var curlGlow = new System.Windows.Shapes.Path { Data = Spiral(7, 0, 6.2, 2.2, 190, 400, 2.8), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 1.8 } };
        var curlCore = new System.Windows.Shapes.Path { Data = Spiral(7, 0, 6.2, 2.2, 190, 400, 1.3) };
        curl.Children.Add(curlGlow);
        curl.Children.Add(curlCore);
        _windCurl.Add(curlGlow);
        _windCurl.Add(curlCore);
        WindFront.Children.Insert(0, curl);
        UpdateWind(0);
    }

    /// <summary>Redraws every brush stroke for a point of the spin (0 to 1): each ring has orbited that share of its turns.</summary>
    private void UpdateWind(double progress)
    {
        foreach (var s in _windStrokes)
        {
            double phase = s.Ring.Turns * 360 * progress + s.Strand.Start;
            var (back, front) = RingStroke(s.Ring, phase, s.Strand.Span, s.Strand.Offset, s.Strand.Width);
            s.BackCore.Data = back;
            s.FrontCore.Data = front;
            if (!s.Strand.Wisp)
            {
                var (backGlow, frontGlow) = RingStroke(s.Ring, phase, s.Strand.Span, s.Strand.Offset, s.Strand.Width * WindGlowScale);
                s.BackGlow.Data = backGlow;
                s.FrontGlow.Data = frontGlow;
            }
        }
    }

    // A tapered stroke along a tilted ellipse, in screen space: thickest a little after its head, sharp at both ends, thicker on the
    // near side; returned as the part behind him (far half of the ring) and the part in front (near half).
    private static (Geometry Back, Geometry Front) RingStroke(WindRing ring, double startDegrees, double spanDegrees, double offset, double width, int steps = 36)
    {
        double tilt = ring.Tilt * Math.PI / 180, cosT = Math.Cos(tilt), sinT = Math.Sin(tilt);
        double rx = ring.RadiusX + offset, ry = ring.RadiusY + offset * ring.RadiusY / ring.RadiusX;
        var back = new PathGeometry();
        var front = new PathGeometry();
        var outer = new List<Point>();
        var inner = new List<Point>();
        bool? runFront = null;
        void Flush()
        {
            if (outer.Count > 1 && runFront is { } isFront)
            {
                inner.Reverse();
                var figure = new PathFigure { StartPoint = outer[0], IsClosed = true, IsFilled = true };
                figure.Segments.Add(new PolyLineSegment(outer.Skip(1), false));
                figure.Segments.Add(new PolyLineSegment(inner, false));
                (isFront ? front : back).Figures.Add(figure);
            }
            outer.Clear();
            inner.Clear();
        }
        for (int i = 0; i <= steps; i++)
        {
            double u = (double)i / steps;
            double a = (startDegrees + spanDegrees * u) * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            // The point and the tangent on the ellipse, tilted, placed round his body.
            double ex = rx * cos, ey = ry * sin, tx = -rx * sin, ty = ry * cos;
            double x = 15 + ex * cosT - ey * sinT, y = ring.CenterY + ex * sinT + ey * cosT;
            double dx = tx * cosT - ty * sinT, dy = tx * sinT + ty * cosT, length = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
            double nx = -dy / length, ny = dx / length;
            bool isFront = sin > 0;   // the lower half of the ellipse is the side nearer the viewer
            double near = 0.72 + 0.5 * (sin + 1) / 2;
            double half = width / 2 * near * Math.Pow(Math.Sin(Math.PI * Math.Pow(u, 0.65)), 0.8);
            if (runFront is { } current && current != isFront)
            {
                // Close the run on the edge point so behind and in front meet without a gap.
                outer.Add(new Point(x + nx * half, y + ny * half));
                inner.Add(new Point(x - nx * half, y - ny * half));
                Flush();
            }
            runFront = isFront;
            outer.Add(new Point(x + nx * half, y + ny * half));
            inner.Add(new Point(x - nx * half, y - ny * half));
        }
        Flush();
        back.Freeze();
        front.Freeze();
        return (back, front);
    }

    // A brush stroke along a spiral round (cx, cy), from radius r0 to r1 between two angles: the curl.
    private static Geometry Spiral(double cx, double cy, double r0, double r1, double fromDegrees, double toDegrees, double width, int steps = 32)
    {
        var outer = new List<Point>(steps + 1);
        var inner = new List<Point>(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            double u = (double)i / steps;
            double a = (fromDegrees + (toDegrees - fromDegrees) * u) * Math.PI / 180, r = r0 + (r1 - r0) * u;
            double half = width / 2 * Math.Pow(Math.Sin(Math.PI * Math.Pow(u, 0.65)), 0.8);
            outer.Add(new Point(cx + (r + half) * Math.Cos(a), cy + (r + half) * Math.Sin(a)));
            inner.Add(new Point(cx + (r - half) * Math.Cos(a), cy + (r - half) * Math.Sin(a)));
        }
        inner.Reverse();
        var figure = new PathFigure { StartPoint = outer[0], IsClosed = true, IsFilled = true };
        figure.Segments.Add(new PolyLineSegment(outer.Skip(1), false));
        figure.Segments.Add(new PolyLineSegment(inner, false));
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    private void StartWind()
    {
        // The wind takes the colours of the mascot coming round: when the mascot itself changes, the one he turns into.
        var windKind = _pendingKind ?? _kind;
        bool electricWind = windKind == MochiDock.Core.MascotKind.Kuro;   // Kuro's whirlwind is electric yellow; the others follow their own colours
        bool matchaWind = windKind == MochiDock.Core.MascotKind.MatchaMochi, hojichaWind = windKind == MochiDock.Core.MascotKind.HojichaMochi;
        var core = Ink(electricWind ? "#FFF1B0" : matchaWind ? "#F5F0DF" : hojichaWind ? "#F6EBDC" : "#F4F4F8");
        var glow = Ink(electricWind ? "#CCFFD43B" : matchaWind ? "#CC4E6B36" : hojichaWind ? "#CCE0A96D" : "#CCD4BC8E");
        var inner = Ink(electricWind ? "#FFD43B" : matchaWind ? "#85B957" : hojichaWind ? "#E8C38A" : "#F3E2BD");
        var wisp = Ink(electricWind ? "#CC4A5190" : matchaWind ? "#CC4E6B36" : hojichaWind ? "#CCE8C38A" : "#CCEBEBF0");
        foreach (var s in _windStrokes)
        {
            var fill = s.Strand.Wisp ? wisp : s.Strand.Inner ? inner : core;
            s.FrontCore.Fill = fill;
            s.BackCore.Fill = fill;
            s.BackCore.Opacity = 0.7;              // the far side is dimmer
            s.FrontGlow.Fill = s.BackGlow.Fill = glow;
            s.BackGlow.Opacity = 0.6;
            if (s.Strand.Wisp) { s.FrontCore.BeginAnimation(OpacityProperty, Loop(1, 0.2, 110)); s.BackCore.BeginAnimation(OpacityProperty, Loop(0.6, 0.1, 130)); }
        }
        _windCurl[0].Fill = glow;
        _windCurl[1].Fill = core;
        DustA.Fill = DustB.Fill = DustC.Fill = Ink(electricWind ? "#55FFD43B" : _isMatcha ? "#554E6B36" : _isHojicha ? "#55E0A96D" : "#55D4BC8E");
        UpdateWind(0);

        WindBack.Visibility = WindFront.Visibility = Visibility.Visible;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(70));
        WindBack.BeginAnimation(OpacityProperty, fadeIn);
        WindFront.BeginAnimation(OpacityProperty, fadeIn);
        // The curl swings in over the spin; the funnel rises a little like a small tornado lifting.
        _curlSwing?.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-75, 20, TurnDuration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        var rise = new DoubleAnimation(0.8, -1.5, TurnDuration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } };
        WindBackRise.BeginAnimation(TranslateTransform.YProperty, rise);
        WindFrontRise.BeginAnimation(TranslateTransform.YProperty, rise);
        var puff = new DoubleAnimation(0.5, 1.45, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        DustScale.BeginAnimation(ScaleTransform.ScaleXProperty, puff);
        DustScale.BeginAnimation(ScaleTransform.ScaleYProperty, puff);
        DustPuffs.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(550)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
    }

    private void StopWind(bool fade)
    {
        void Clear()
        {
            WindBack.Visibility = WindFront.Visibility = Visibility.Collapsed;
            foreach (var s in _windStrokes) { s.FrontCore.BeginAnimation(OpacityProperty, null); s.BackCore.BeginAnimation(OpacityProperty, null); }
            _curlSwing?.BeginAnimation(RotateTransform.AngleProperty, null);
            WindBackRise.BeginAnimation(TranslateTransform.YProperty, null);
            WindFrontRise.BeginAnimation(TranslateTransform.YProperty, null);
            DustScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            DustScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            DustPuffs.BeginAnimation(OpacityProperty, null);
            WindBack.BeginAnimation(OpacityProperty, null);
            WindFront.BeginAnimation(OpacityProperty, null);
            WindBack.Opacity = WindFront.Opacity = 0;
        }
        if (!fade) { Clear(); return; }
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.HoldEnd };
        fadeOut.Completed += (_, _) => { if (!_spinning) Clear(); };
        WindBack.BeginAnimation(OpacityProperty, fadeOut);
        WindFront.BeginAnimation(OpacityProperty, fadeOut);
    }

    private enum HeadsetMood { Music, Gaming, Meeting }

    private string ThemeName => ThemeNameOf(_theme);

    // The light Matcha ground: Kuro shows no glow there (it would smear into a muddy halo on oat) and wears the soft black shadow instead.
    private bool _onLightGround => MochiDock.Core.MascotRim.IsLightGround(ThemeName);
    private bool _kuroGlows => _isKuro && !_onLightGround;

    internal static string ThemeNameOf(MascotTheme theme) => theme switch
    {
        MascotTheme.Matcha => MochiDock.Core.ThemePolicy.Matcha,
        MascotTheme.Hojicha => MochiDock.Core.ThemePolicy.Hojicha,
        MascotTheme.KuroNight => MochiDock.Core.ThemePolicy.KuroNight,
        MascotTheme.Penguin => MochiDock.Core.ThemePolicy.Penguin,
        _ => MochiDock.Core.ThemePolicy.Default,
    };

    // The headset matches the mascot (MascotHeadset); the face is told by marks: red lights on the cups for the gaming faces, the
    // microphone for a meeting. The cats wear the band behind their ears (HeadbandBackLayer), Mochi in front.
    // Shows the headset of a face. The cats wear none (a human headset sits badly on ears): their Music, Gaming and Meeting faces have a
    // badge instead (MascotBadge.For(mood, kind)), so every headset layer stays hidden for them.
    private void ShowHeadset(HeadsetMood mood)
    {
        ApplyHeadset(mood);
        if (_isCat)
        {
            HeadphonesLayer.Visibility = MicBoom.Visibility = Visibility.Collapsed;
            return;
        }
        HeadphonesLayer.Visibility = Visibility.Visible;
        if (mood == HeadsetMood.Meeting) MicBoom.Visibility = Visibility.Visible;
    }

    private void ApplyHeadset(HeadsetMood mood)    {
        var h = MochiDock.Core.MascotHeadset.For(_kind, ThemeName);
        var band = Ink(h.Band);
        var rim = Ink(h.BandRim);
        HeadbandArc.Stroke = HeadbandBack.Stroke = band;
        HeadbandRim.Stroke = HeadbandBackRim.Stroke = rim;
        HeadbandArc.Visibility = HeadbandRim.Visibility = _hasEars ? Visibility.Collapsed : Visibility.Visible;
        HeadbandBackLayer.Opacity = _hasEars ? 1 : 0;
        EarCupLeft.Background = EarCupRight.Background = Ink(h.Cup);
        var ring = Ink(h.CupRing);
        EarCupLeft.BorderBrush = EarCupRight.BorderBrush = ring;
        HeadsetLedLeft.Visibility = HeadsetLedRight.Visibility = mood == HeadsetMood.Gaming ? Visibility.Visible : Visibility.Collapsed;
        MicBoomArm.Stroke = ring;
        MicBoomTip.Fill = ring;
    }

    // Gaming: a determined face. The eyes are cut slanted at the top (the cartoon way to look focused; Mochi has no eyebrows and no mouth),
    // a cool slate tint and a red gaming headset.
    // Still on purpose: ApplyBaseMood has already frozen the gaze, and these eyes do not blink.
    private void ApplyFocusedFace()
    {
        SetTint(new[] { "#E3E8F2", "#C3CCE0", "#5B6B8C", "#40FF7896" }, new[] { "#9DB8A9", "#7A9A8A", "#3F6656", "#40FF7896" }, animate: false);
        ShowEyes(Eyes.Determ);
        ShowHeadset(HeadsetMood.Gaming);
    }

    private void ResetExtras()
    {
        foreach (UIElement element in new UIElement[]
        {
            TearDrop, TearDropRight, StartleLines, ConfettiGroup,
            LeftDetermEye, RightDetermEye, LeftFlatEye, RightFlatEye, LeftDroopEye, RightDroopEye, LeftSpiralEye, RightSpiralEye,
            LeftWideEye, RightWideEye, LeftRoundEye, RightRoundEye, LeftLidEye, RightLidEye,
            IcicleGroup, StarsGroup,
            StarEyes, CoinEyes, Sunglasses, BoltOrbit, RainGroup, ScarfGroup,
            PartyHat, MicBoom, StatusBadge, MusicNote,
        }) element.Visibility = Visibility.Collapsed;
        StopMusicNote();
        StopPenguinExtras();
        StopUsagiEarWiggle();
        StopPaws();
        BodyTiltTransform?.BeginAnimation(RotateTransform.AngleProperty, null);
        if (BodyTiltTransform != null) BodyTiltTransform.Angle = 0;
        BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (BodyScaleTransform != null) { BodyScaleTransform.ScaleX = 1; BodyScaleTransform.ScaleY = 1; }
        LeftPillShift.X = RightPillShift.X = LeftPillShift.Y = RightPillShift.Y = 0;
        BadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        BadgeScale.ScaleX = BadgeScale.ScaleY = 1;

        BoltOrbitRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        BoltOrbitRotate.Angle = 0;
        foreach (var bolt in new[] { BoltA, BoltB, BoltC }) { bolt.BeginAnimation(OpacityProperty, null); bolt.Opacity = 1; }
        RainT.BeginAnimation(TranslateTransform.YProperty, null);
        RainGroup.BeginAnimation(OpacityProperty, null);
        RainT.Y = 0;
        RainGroup.Opacity = 1;
        ApplyHeadset(HeadsetMood.Music);   // the plain matching headset; the gaming faces add red lights, a meeting the microphone
        TearRightT.BeginAnimation(TranslateTransform.YProperty, null);
        TearDropRight.BeginAnimation(OpacityProperty, null);
        TearRightT.Y = 0;
        TearDropRight.Opacity = 1;
        ConfettiT.BeginAnimation(TranslateTransform.YProperty, null);
        ConfettiGroup.BeginAnimation(OpacityProperty, null);
        ConfettiGroup.Opacity = 1;
        ConfettiT.Y = 0;
        TearT.BeginAnimation(TranslateTransform.YProperty, null);
        TearDrop.BeginAnimation(OpacityProperty, null);
        TearT.Y = 0;
        TearDrop.Opacity = 1;
        SweatTransform.BeginAnimation(TranslateTransform.YProperty, null);
        SweatDrop.BeginAnimation(OpacityProperty, null);
        LeftSpiralRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        RightSpiralRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        foreach (var star in new[] { StarA, StarB, StarC }) star.BeginAnimation(OpacityProperty, null);
        BodyBounceTransform.BeginAnimation(TranslateTransform.XProperty, null);
        BodyBounceTransform.X = 0;
        if (_audioPulseTimer is { IsEnabled: true } && Mood != MascotMood.Music) UpdateAudioPulseTimer();
        SweatTransform.Y = 0;
        SweatDrop.Opacity = 1;
        StarA.Opacity = StarB.Opacity = StarC.Opacity = 1;
        _electricFace = false;
        StopCrackle();
        SetThemeBaseTint();
    }

    // Body colours: the gradient eases to the new tint; the edge and the cheeks switch at once.
    private void SetTint(string top, string bottom, string edge, string cheek, bool animate = true)
    {
        // Kuro: the body is always charcoal; the face's own colour goes into the rim and the glow instead.
        KuroTint? kuro = null;
        if (_isKuro)
        {
            kuro = MochiDock.Core.MascotTint.KuroNight(new[] { top, bottom, edge, cheek });
            if (_onLightGround) kuro = MochiDock.Core.MascotTint.OnLightGround(kuro.Value);   // no glow on Matcha: a deep gold rim instead
            top = kuro.Value.BodyTop;
            bottom = kuro.Value.BodyBottom;
        }
        else if (_isShiro)
        {
            // Shiro: Mochi's normal tints on every theme with a white body for the neutral faces; the Electric face stays white too.
            var shiro = MochiDock.Core.ShiroTint.For(new[] { top, bottom, edge, cheek }, ThemeName, forceNeutral: _electricFace);
            (top, bottom, edge, cheek) = (shiro.Top, shiro.Bottom, shiro.Edge, shiro.Cheek);
        }
        else if (_isPenguin)
        {
            // Pengu keeps his charcoal hood and cream face mask; strong moods tint the hood so they read clearly on Pengu too.
            bool neutral = string.Equals(top, "#EDEDEF", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(top, "#9CCBEA", StringComparison.OrdinalIgnoreCase))
            {
                top = "#3E5C7A"; bottom = "#253A52"; edge = "#7CC4F5";
            }
            else if (string.Equals(top, "#F8C9C2", StringComparison.OrdinalIgnoreCase) || string.Equals(top, "#F9D2B2", StringComparison.OrdinalIgnoreCase))
            {
                top = "#5E3840"; bottom = "#3C232B"; edge = "#E56B6F";
            }
            else if (string.Equals(top, "#FCEFC4", StringComparison.OrdinalIgnoreCase) || string.Equals(top, "#FFF6E0", StringComparison.OrdinalIgnoreCase))
            {
                top = "#4B4C62"; bottom = "#2E2F42"; edge = "#F2C14E";
            }
            else
            {
                top = "#4A556D";
                bottom = "#2C3446";
                if (neutral) edge = PenguIceRim;   // his frost rim, the penguin's signature colour (Kuro's is gold)
            }
            cheek = "#00000000";
        }
        else if (_isUsagi)
        {
            if (string.Equals(top, "#EDEDEF", StringComparison.OrdinalIgnoreCase))
            {
                top = "#FAF7F4"; bottom = "#E4DFDC"; edge = "#C5BFC2"; cheek = "#80FF98B8";
            }
        }
        else if (_isShiba)
        {
            if (string.Equals(top, "#EDEDEF", StringComparison.OrdinalIgnoreCase))
            {
                top = "#E6A254"; bottom = "#C67B30"; edge = "#9E5E1E";
            }
            cheek = "#00000000";
        }
        else if (_isKuma)
        {
            if (string.Equals(top, "#EDEDEF", StringComparison.OrdinalIgnoreCase))
            {
                top = "#9E6B47"; bottom = "#764B2E"; edge = "#5A3720"; cheek = "#78FFA080";
            }
        }
        // Grey Mochi, Hojicha Mochi and Shiro on the Matcha ground: a darker rim (and a thicker one, see ApplyCatParts) so they stay visible there.
        if (!_isKuro && MochiDock.Core.MascotRim.NeedsDarkRim(_kind, ThemeName)) edge = MochiDock.Core.MascotRim.OnLightGround(edge);
        var topColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(top);
        var bottomColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bottom);
        BodyGradStopTop.BeginAnimation(GradientStop.ColorProperty, null);
        BodyGradStopBottom.BeginAnimation(GradientStop.ColorProperty, null);
        if (animate && AnimationsEnabled && IsLoaded)   // a control that is not shown yet takes the colour at once
        {
            BodyGradStopTop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(topColor, TimeSpan.FromMilliseconds(300)));
            BodyGradStopBottom.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(bottomColor, TimeSpan.FromMilliseconds(300)));
        }
        else
        {
            BodyGradStopTop.Color = topColor;
            BodyGradStopBottom.Color = bottomColor;
        }
        if (kuro is KuroTint look) { ApplyKuroLook(look); return; }
        MochiBodyBorder.BorderBrush = Ink(edge);
        LeftCheek.Fill = Ink(cheek);
        RightCheek.Fill = Ink(cheek);
        if (_isPenguin && PenguFlipperLeft != null)
        {
            // The flippers and the tuft are part of the hood: its colours and its rim, so an angry red hood has red-rimmed flippers too.
            PenguFlipperLeft.Fill = PenguFlipperRight.Fill = Ink(bottom);
            PenguTuft.Fill = Ink(top);
            PenguFlipperLeft.Stroke = PenguFlipperRight.Stroke = PenguTuft.Stroke = Ink(edge);
        }
        if (_isShiro)
        {
            // The ears and the tail take the body's top colour and its edge colour, so a red Angry Shiro has red ears too.
            EarLeft.Fill = EarRight.Fill = TailShape.Fill = Ink(top);
            CatOutline.Stroke = CatEarOutlineLeft.Stroke = CatEarOutlineRight.Stroke = TailShape.Stroke = Ink(edge);
        }
        else if (_isUsagi && UsagiEarLeft != null && UsagiEarRight != null)
        {
            UsagiEarLeft.Fill = UsagiEarRight.Fill = Ink(top);
            UsagiEarLeft.Stroke = UsagiEarRight.Stroke = Ink(edge);
        }
        else if (_isShiba && ShibaEarLeft != null && ShibaEarRight != null)
        {
            ShibaEarLeft.Fill = ShibaEarRight.Fill = Ink(top);
            ShibaEarLeft.Stroke = ShibaEarRight.Stroke = Ink(edge);
        }
        else if (_isKuma && KumaEarLeft != null && KumaEarRight != null)
        {
            KumaEarLeft.Fill = KumaEarRight.Fill = Ink(top);
            KumaEarLeft.Stroke = KumaEarRight.Stroke = Ink(edge);
        }
    }

    // The plain starting point of every extra face: pill eyes visible and the accessories hidden.
    private void ResetEyesForExtraMood()
    {
        ShowEyes(Eyes.Pill);
        HeadphonesLayer.Visibility = Visibility.Collapsed;
        SweatDrop.Visibility = Visibility.Collapsed;
        BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, null);
    }

    // The eye shapes a face can wear (all drawn with MascotEyeBrush, so Kuro's yellow ink works). The overlays for Electric (star eyes), Money
    // (coin eyes) and Sunny (sunglasses) are separate canvases that the face shows on top of None.
    private enum Eyes { Pill, Happy, Sleepy, Determ, Flat, Droop, Spiral, Wide, Round, Lid, None }

    private void ShowEyes(Eyes kind)
    {
        static Visibility V(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        LeftPillEye.Visibility = RightPillEye.Visibility = V(kind == Eyes.Pill);
        LeftPillShine.Visibility = RightPillShine.Visibility = V(kind == Eyes.Pill && _isPenguin);
        LeftHappyEye.Visibility = RightHappyEye.Visibility = V(kind == Eyes.Happy);
        LeftSleepyEye.Visibility = RightSleepyEye.Visibility = V(kind == Eyes.Sleepy);
        LeftDetermEye.Visibility = RightDetermEye.Visibility = V(kind == Eyes.Determ);
        LeftFlatEye.Visibility = RightFlatEye.Visibility = V(kind == Eyes.Flat);
        LeftDroopEye.Visibility = RightDroopEye.Visibility = V(kind == Eyes.Droop);
        LeftSpiralEye.Visibility = RightSpiralEye.Visibility = V(kind == Eyes.Spiral);
        LeftWideEye.Visibility = RightWideEye.Visibility = V(kind == Eyes.Wide);
        LeftRoundEye.Visibility = RightRoundEye.Visibility = V(kind == Eyes.Round);
        LeftLidEye.Visibility = RightLidEye.Visibility = V(kind == Eyes.Lid);
    }

    private static DoubleAnimation Loop(double from, double to, int milliseconds, bool reverse = true, IEasingFunction? easing = null) => MotionTokens.Endless(new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
    {
        AutoReverse = reverse,
        EasingFunction = easing,
    });

    // ---------------- The status badge ----------------
    // One plump 3D squircle charm (MascotBadge says which glyph, colour and placement each face/mascot gets).
    // The glyph shapes are bolded paths in about a -4..4 unit box inside the 13.5 x 13.5 charm so they stay readable at compact dock size.
    internal static readonly Dictionary<string, Geometry> BadgeGlyphs = new()
    {
        ["exclaim"] = Glyph("M -1.1,-3.9 L 1.1,-3.9 L 0.8,1.1 L -0.8,1.1 Z M 0,1.9 A 1.1,1.1 0 1 1 0,4.1 A 1.1,1.1 0 1 1 0,1.9 Z"),
        ["z"] = Glyph("M -2.8,-3.1 L 2.8,-3.1 L 2.8,-1.7 L -0.7,1.7 L 2.9,1.7 L 2.9,3.1 L -2.9,3.1 L -2.9,1.7 L 0.6,-1.7 L -2.8,-1.7 Z"),
        ["moon"] = Glyph("M 0.9,-3.8 A 4.0,4.0 0 1 0 3.7,1.6 A 3.1,3.1 0 0 1 0.9,-3.8 Z"),
        ["cup"] = Glyph("M -3.6,-2.7 L 1.5,-2.7 L 1.5,1.8 A 1.6,1.6 0 0 1 -0.1,3.4 L -2.0,3.4 A 1.6,1.6 0 0 1 -3.6,1.8 Z M 1.5,-1.8 L 2.8,-1.8 C 3.7,-1.8 4.1,-1.1 4.1,-0.1 L 4.1,0.5 C 4.1,1.5 3.7,2.2 2.8,2.2 L 1.5,2.2 L 1.5,1.1 L 2.6,1.1 C 2.9,1.1 3.0,0.8 3.0,0.4 L 3.0,0.0 C 3.0,-0.4 2.9,-0.7 2.6,-0.7 L 1.5,-0.7 Z"),
        ["bell"] = Glyph("M 0,-3.9 C -2.4,-3.9 -3.1,-1.7 -3.1,0.3 L -3.9,1.9 L 3.9,1.9 L 3.1,0.3 C 3.1,-1.7 2.4,-3.9 0,-3.9 Z M -1.3,2.5 L 1.3,2.5 A 1.3,1.3 0 0 1 -1.3,2.5 Z"),
        ["pause"] = Glyph("M -2.8,-3.2 L -0.8,-3.2 L -0.8,3.2 L -2.8,3.2 Z M 0.8,-3.2 L 2.8,-3.2 L 2.8,3.2 L 0.8,3.2 Z"),
        ["trophy"] = Glyph("M -2.7,-3.7 L 2.7,-3.7 L 2.7,-0.2 C 2.7,1.4 1.5,2.3 0,2.3 C -1.5,2.3 -2.7,1.4 -2.7,-0.2 Z M -2.7,-2.9 L -4.1,-2.9 L -4.1,-0.3 L -2.7,-0.3 L -2.7,-1.1 L -3.3,-1.1 L -3.3,-2.1 L -2.7,-2.1 Z M 2.7,-2.9 L 4.1,-2.9 L 4.1,-0.3 L 2.7,-0.3 L 2.7,-1.1 L 3.3,-1.1 L 3.3,-2.1 L 2.7,-2.1 Z M -0.8,2.1 L 0.8,2.1 L 0.8,2.8 L 2.4,2.8 L 2.4,3.9 L -2.4,3.9 L -2.4,2.8 L -0.8,2.8 Z"),
        ["clock"] = Glyph("F0 M 0,-3.9 A 3.9,3.9 0 1 1 0,3.9 A 3.9,3.9 0 1 1 0,-3.9 Z M 0,-2.7 A 2.7,2.7 0 1 0 0,2.7 A 2.7,2.7 0 1 0 0,-2.7 Z M -0.6,-2.0 L 0.6,-2.0 L 0.6,0.4 L 2.1,0.4 L 2.1,1.5 L -0.6,1.5 Z"),
        ["battery"] = Glyph("F0 M -4.0,-2.5 L 2.9,-2.5 L 2.9,2.5 L -4.0,2.5 Z M -2.9,-1.4 L 1.8,-1.4 L 1.8,1.4 L -2.9,1.4 Z M -2.4,-0.9 L -1.0,-0.9 L -1.0,0.9 L -2.4,0.9 Z M 2.9,-1.2 L 4.1,-1.2 L 4.1,1.2 L 2.9,1.2 Z"),
        ["up"] = Glyph("M 0,-3.6 L 3.8,2.8 L -3.8,2.8 Z"),
        ["down"] = Glyph("M 0,3.6 L 3.8,-2.8 L -3.8,-2.8 Z"),
        ["sun"] = Glyph("M 0,-2.0 A 2.0,2.0 0 1 1 0,2.0 A 2.0,2.0 0 1 1 0,-2.0 Z M -0.55,-4.0 L 0.55,-4.0 L 0.55,-2.7 L -0.55,-2.7 Z M -0.55,2.7 L 0.55,2.7 L 0.55,4.0 L -0.55,4.0 Z M -4.0,-0.55 L -2.7,-0.55 L -2.7,0.55 L -4.0,0.55 Z M 2.7,-0.55 L 4.0,-0.55 L 4.0,0.55 L 2.7,0.55 Z M 2.0,-3.2 L 3.2,-2.0 L 2.4,-1.2 L 1.2,-2.4 Z M -2.0,-3.2 L -3.2,-2.0 L -2.4,-1.2 L -1.2,-2.4 Z M 2.0,3.2 L 3.2,2.0 L 2.4,1.2 L 1.2,2.4 Z M -2.0,3.2 L -3.2,2.0 L -2.4,1.2 L -1.2,2.4 Z"),
        ["umbrella"] = Glyph("M -3.9,0.5 A 3.9,3.9 0 0 1 3.9,0.5 Z M -0.45,0.5 L 0.45,0.5 L 0.45,2.9 C 0.45,3.7 -0.2,4.0 -0.9,4.0 C -1.6,4.0 -2.1,3.5 -2.1,2.7 L -1.2,2.7 C -1.2,3.1 -1.0,3.2 -0.8,3.2 C -0.6,3.2 -0.45,3.0 -0.45,2.7 Z"),
        ["snow"] = Glyph("F1 M -4.0,-0.75 L 4.0,-0.75 L 4.0,0.75 L -4.0,0.75 Z M 1.35,3.84 L 2.65,3.09 L -1.35,-3.84 L -2.65,-3.09 Z M -1.35,3.84 L -2.65,3.09 L 1.35,-3.84 L 2.65,-3.09 Z"),
        ["cloud"] = Glyph("M -3.4,2.3 A 2.1,2.1 0 0 1 -2.7,-1.5 A 2.8,2.8 0 0 1 2.5,-1.8 A 2.2,2.2 0 0 1 3.5,2.3 Z"),
        ["timer"] = Glyph("F0 M 0,-2.9 A 3.4,3.4 0 1 1 0,3.9 A 3.4,3.4 0 1 1 0,-2.9 Z M 0,-1.8 A 2.3,2.3 0 1 0 0,2.8 A 2.3,2.3 0 1 0 0,-1.8 Z M -0.5,-1.3 L 0.5,-1.3 L 0.5,1.1 L -0.5,1.1 Z M -1.2,-4.1 L 1.2,-4.1 L 1.2,-3.2 L -1.2,-3.2 Z"),
        ["tick"] = Glyph("M -3.7,0.3 L -2.3,-1.2 L -0.8,0.3 L 2.4,-3.1 L 3.8,-1.7 L -0.8,3.2 Z"),
        ["note"] = Glyph("F1 M 0.6,-3.8 L 2.1,-3.8 L 2.1,2.4 L 0.6,2.4 Z M 2.1,-3.8 L 4.0,-2.5 L 4.0,-0.7 L 2.1,-2.0 Z M -0.8,0.9 A 2.1,1.6 0 1 1 -0.8,4.1 A 2.1,1.6 0 1 1 -0.8,0.9 Z"),
        ["controller"] = Glyph("F0 M -4.0,-0.8 C -4.0,-2.4 -2.9,-3.0 -1.8,-3.0 L 1.8,-3.0 C 2.9,-3.0 4.0,-2.4 4.0,-0.8 L 4.3,2.2 C 4.4,3.4 3.8,3.9 3.0,3.9 C 2.2,3.9 1.8,3.5 1.4,2.8 L 0.9,2.1 L -0.9,2.1 L -1.4,2.8 C -1.8,3.5 -2.2,3.9 -3.0,3.9 C -3.8,3.9 -4.4,3.4 -4.3,2.2 Z M -2.6,-0.45 L -1.7,-0.45 L -1.7,-1.35 L -0.95,-1.35 L -0.95,-0.45 L -0.05,-0.45 L -0.05,0.3 L -0.95,0.3 L -0.95,1.2 L -1.7,1.2 L -1.7,0.3 L -2.6,0.3 Z M 2.2,-0.9 A 0.7,0.7 0 1 1 0.8,-0.9 A 0.7,0.7 0 1 1 2.2,-0.9 Z M 3.3,0.45 A 0.7,0.7 0 1 1 1.9,0.45 A 0.7,0.7 0 1 1 3.3,0.45 Z"),
        ["mic"] = Glyph("F1 M -1.5,-2.4 A 1.5,1.5 0 0 1 1.5,-2.4 L 1.5,0.4 A 1.5,1.5 0 0 1 -1.5,0.4 Z M -3.1,-0.6 L -2.15,-0.6 A 2.15,2.15 0 0 0 2.15,-0.6 L 3.1,-0.6 A 3.1,3.1 0 0 1 -3.1,-0.6 Z M -0.55,2.3 L 0.55,2.3 L 0.55,3.3 L -0.55,3.3 Z M -2.1,3.2 L 2.1,3.2 L 2.1,4.0 L -2.1,4.0 Z"),
        ["dumbbell"] = Glyph("M -4.0,-2.0 L -2.9,-2.0 L -2.9,2.0 L -4.0,2.0 Z M -2.6,-3.1 L -1.3,-3.1 L -1.3,3.1 L -2.6,3.1 Z M -1.3,-0.85 L 1.3,-0.85 L 1.3,0.85 L -1.3,0.85 Z M 1.3,-3.1 L 2.6,-3.1 L 2.6,3.1 L 1.3,3.1 Z M 2.9,-2.0 L 4.0,-2.0 L 4.0,2.0 L 2.9,2.0 Z"),
        ["utensils"] = Glyph("M -3.4,-3.8 L -2.6,-3.8 L -2.6,-1.1 L -2.2,-1.1 L -2.2,-3.8 L -1.5,-3.8 L -1.5,-1.1 L -1.1,-1.1 L -1.1,-3.8 L -0.4,-3.8 L -0.4,-0.7 C -0.4,0.2 -0.9,0.7 -1.35,0.9 L -1.35,3.8 L -2.45,3.8 L -2.45,0.9 C -2.9,0.7 -3.4,0.2 -3.4,-0.7 Z M 1.1,-3.8 C 2.6,-3.8 3.3,-2.5 3.3,-0.6 L 3.3,0.7 L 2.2,0.7 L 2.2,3.8 L 1.1,3.8 Z"),
        ["briefcase"] = Glyph("F0 M -3.9,-1.7 L 3.9,-1.7 C 4.1,-1.7 4.1,-1.5 4.1,-1.3 L 4.1,3.2 C 4.1,3.6 3.8,3.9 3.4,3.9 L -3.4,3.9 C -3.8,3.9 -4.1,3.6 -4.1,3.2 L -4.1,-1.3 C -4.1,-1.5 -4.1,-1.7 -3.9,-1.7 Z M -1.8,-1.7 L -1.8,-3.1 C -1.8,-3.6 -1.4,-3.9 -0.9,-3.9 L 0.9,-3.9 C 1.4,-3.9 1.8,-3.6 1.8,-3.1 L 1.8,-1.7 L 0.9,-1.7 L 0.9,-2.8 L -0.9,-2.8 L -0.9,-1.7 Z M -1.0,0.4 L 1.0,0.4 L 1.0,1.5 L -1.0,1.5 Z"),
    };

    private static Geometry Glyph(string data)
    {
        var raw = Geometry.Parse(data);
        var b = raw.Bounds;
        if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
        {
            double dx = (10.0 - b.Width) / 2.0 - b.Left;
            double dy = (10.0 - b.Height) / 2.0 - b.Top;
            var centered = raw.Clone();
            centered.Transform = new TranslateTransform(dx, dy);
            centered.Freeze();
            return centered;
        }
        raw.Freeze();
        return raw;
    }

    internal static Geometry RawFrozen(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    internal static System.Windows.Media.Color ParseHexColor(string hex) =>
        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);

    // Shows the badge of the face (none for the faces the eyes tell). Notice and New message pop it in once and pulse it once, no loop.
    private void ApplyBadge(MascotMood mood)
    {
        var style = BadgeStyleOverride ?? CurrentBadgeStyle;
        if (!ShowCornerBadge || style == MochiDock.Core.MascotBadgeStyle.Off || MochiDock.Core.MascotBadge.For(mood, _kind) is not { } b)
        {
            StatusBadge.Visibility = Visibility.Collapsed;
            return;
        }

        var glyph = BadgeGlyphs.TryGetValue(b.Glyph, out var g) ? g : Geometry.Empty;
        var shades = MochiDock.Core.MascotBadge.ShadePair(b.Fill);
        var pos = MochiDock.Core.MascotBadge.PlacementFor(_kind, style);

        BadgeCharm.Visibility = Visibility.Collapsed;
        BadgeBubble.Visibility = Visibility.Collapsed;
        BadgeSticker.Visibility = Visibility.Collapsed;

        switch (style)
        {
            case MochiDock.Core.MascotBadgeStyle.Bubble:
            {
                BadgeBubbleGlyph.Data = glyph;
                BadgeBubbleGlyphShadow.Data = glyph;
                BadgeBubbleGlyph.Fill = Ink(b.Fill);
                var border = Ink(MochiDock.Core.ThemePolicy.Normalize(ThemeName) == MochiDock.Core.ThemePolicy.Matcha
                    ? MochiDock.Core.MascotBadge.DarkRing
                    : "#B8C0D0");
                BadgeBubbleBody.BorderBrush = border;
                BadgeBubbleTail.Stroke = border;
                BadgeBubbleTail.Fill = Ink(_isCat ? "#F7F8FB" : "#E4E8F0");
                BadgeBubbleTail.Data = RawFrozen(_isCat
                    ? "M 2.2,2.2 L -0.4,-0.4 L 5.4,1.1 Z"
                    : "M 2.2,11.0 L -0.4,13.6 L 5.4,12.1 Z");
                BadgeBubble.Visibility = Visibility.Visible;
                break;
            }
            case MochiDock.Core.MascotBadgeStyle.Sticker:
            {
                BadgeStickerBack.Data = glyph;
                BadgeStickerFill.Data = glyph;
                BadgeStickerSheen.Data = glyph;
                var ring = Ink(MochiDock.Core.MascotBadge.RingFor(ThemeName, b.Fill));
                BadgeStickerBack.Fill = ring;
                BadgeStickerBack.Stroke = ring;
                StickerGradTop.Color = ParseHexColor(shades.Top);
                StickerGradMid.Color = ParseHexColor(shades.Mid);
                StickerGradBottom.Color = ParseHexColor(shades.Bottom);
                BadgeSticker.Visibility = Visibility.Visible;
                break;
            }
            default:
            {
                BadgeGlyph.Data = glyph;
                BadgeGlyphShadow.Data = glyph;
                BadgeGradTop.Color = ParseHexColor(shades.Top);
                BadgeGradMid.Color = ParseHexColor(shades.Mid);
                BadgeGradBottom.Color = ParseHexColor(shades.Bottom);
                BadgeBody.BorderBrush = Ink(MochiDock.Core.MascotBadge.RingFor(ThemeName, b.Fill));
                BadgeGlyph.Fill = Ink(b.Ink);
                BadgeCharm.Visibility = Visibility.Visible;
                break;
            }
        }

        BadgePos.X = pos.X;
        BadgePos.Y = pos.Y;
        BadgeSize.ScaleX = BadgeSize.ScaleY = pos.Scale;

        StatusBadge.Visibility = Visibility.Visible;
        if (mood is MascotMood.Alert or MascotMood.Excited && !DisableSpin && AnimationsEnabled && IsLoaded && IsVisible) PopBadge();
    }

    private void PopBadge()
    {
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var pop = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            foreach (var (ms, value) in new[] { (0, 0.0), (150, 1.15), (250, 1.0), (420, 1.14), (560, 1.0) })
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseOut }));
            BadgeScale.BeginAnimation(property, pop);
        }
    }

    private void ApplyExtraMood(MascotMood mood)
    {
        ResetEyesForExtraMood();
        bool animate = AnimationsEnabled;
        if (IsStill(mood))
        {
            FaceTransform.X = 0;
            FaceTransform.Y = 0;
            _curX = _curY = _targetX = _targetY = 0;
        }
        switch (mood)
        {
            case MascotMood.Angry:
                // Overdue task: sharp slanted eyes on the red body, and the red clock badge. The body trembles a little.
                SetTint("#F8C9C2", "#EFA79C", "#C0392B", "#99E24B4A");
                ShowEyes(Eyes.Determ);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.XProperty, Loop(-0.4, 0.4, 110));
                break;
            case MascotMood.Hot:
                // Hot: an orange body, flat eyes and a sweat drop.
                SetTint("#F9D2B2", "#F2B089", "#D9622B", "#99E24B4A");
                ShowEyes(Eyes.Flat);
                SweatDrop.Visibility = Visibility.Visible;
                if (_isPenguin) DroopFlippers();   // the heat hits a penguin hardest: his flippers hang limp against his sides
                if (animate)
                {
                    SweatTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, 4, 1000, reverse: false));
                    SweatDrop.BeginAnimation(OpacityProperty, Loop(1, 0.1, 1000, reverse: false));
                }
                break;
            case MascotMood.Freezing:
                // Freezing: a blue body, icicles hanging from the top edge and a shiver.
                SetTint(new[] { "#9CCBEA", "#72AEDB", "#3F7FB5", "#997FB5E8" }, new[] { "#9CCBEA", "#72AEDB", "#3F7FB5", "#997FB5E8" });
                IcicleGroup.Visibility = Visibility.Visible;
                if (_isPenguin)
                {
                    // A penguin loves the cold: the icy hood and icicles still say "freezing", but he beams and flaps instead of shivering.
                    ShowEyes(Eyes.Happy);
                    ShowPenguinChirp(true);
                    FlapFlippers();
                    break;
                }
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.XProperty, Loop(-0.7, 0.7, 60));
                break;
            case MascotMood.Dizzy:
                SetTint(new[] { "#B9AEE0", "#9C8FD0", "#6F63B8", "#66B9A6E6" }, new[] { "#B9AEE0", "#9C8FD0", "#6F63B8", "#66B9A6E6" });
                ShowEyes(Eyes.Spiral);
                StarsGroup.Visibility = Visibility.Visible;
                if (animate)
                {
                    LeftSpiralRotate.BeginAnimation(RotateTransform.AngleProperty, Loop(0, 360, 1200, reverse: false));
                    RightSpiralRotate.BeginAnimation(RotateTransform.AngleProperty, Loop(0, 360, 1200, reverse: false));
                    StarA.BeginAnimation(OpacityProperty, Loop(1, 0.2, 500));
                    StarB.BeginAnimation(OpacityProperty, Loop(0.2, 1, 500));
                    StarC.BeginAnimation(OpacityProperty, Loop(1, 0.2, 650));
                }
                break;
            case MascotMood.Victory:
                // Won the match: a gold body, happy arc eyes and the gold trophy badge (Shiro keeps white with a gold rim).
                SetTint(new[] { "#FCEFC4", "#F4D98A", "#D9A21C", "#99FF7896" }, new[] { "#F2D56A", "#E6BC3A", "#B58A10", "#99FF7896" });
                ShowEyes(Eyes.Happy);
                if (animate)
                {
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.8, 300, easing: new SineEase { EasingMode = EasingMode.EaseOut }));
                    StartCheerPaws();
                }
                if (_isPenguin) ShowPenguinChirp(true);
                break;
            case MascotMood.Defeat:
                // Lost the match: a cool grey-blue tint, sad drooping eyes and a tear from each eye; the body sinks a little.
                SetTint(new[] { "#9FB0CC", "#7F93B5", "#566A8E", "#40FF7896" }, new[] { "#9FB0CC", "#7F93B5", "#566A8E", "#40FF7896" });
                ShowEyes(Eyes.Droop);
                TearDrop.Visibility = TearDropRight.Visibility = Visibility.Visible;
                if (animate)
                {
                    TearT.BeginAnimation(TranslateTransform.YProperty, Loop(0, 3.2, 1400, reverse: false));
                    TearDrop.BeginAnimation(OpacityProperty, Loop(1, 0.1, 1400, reverse: false));
                    TearRightT.BeginAnimation(TranslateTransform.YProperty, Loop(0, 3.2, 1400, reverse: false));
                    TearDropRight.BeginAnimation(OpacityProperty, Loop(1, 0.1, 1400, reverse: false));
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 1.2, TimeSpan.FromMilliseconds(700)) { FillBehavior = FillBehavior.HoldEnd });
                }
                break;
            case MascotMood.Excited:
                // A new message: wide eyes, a bouncing blue body and the red "!" badge that pops in.
                SetTint(new[] { "#8FB0F2", "#6E94E6", "#3F62C8", "#80FF7896" }, new[] { "#8FB0F2", "#6E94E6", "#3F62C8", "#80FF7896" });
                ShowEyes(Eyes.Wide);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -2, 260, easing: new SineEase { EasingMode = EasingMode.EaseOut }));
                break;
            case MascotMood.Surprised:
                // Something just arrived: round "O" eyes and bold startle lines at the top corners; one jump.
                SetTint(new[] { "#FFF6E0", "#F5E2B8", "#D9B35C", "#80FF7896" }, new[] { "#F2D98A", "#E5C05E", "#B8902A", "#80FF7896" });
                ShowEyes(Eyes.Round);
                StartleLines.Visibility = Visibility.Visible;
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -3, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
                break;
            case MascotMood.Cheering:
                // A cheer (a Pomodoro finished): the happy face with confetti falling at the sides of the head.
                SetTint(new[] { "#FFE4EC", "#F7B8CC", "#E0709A", "#99FF7896" }, new[] { "#F2A9C4", "#E98AAE", "#C25581", "#99FF7896" });
                ShowEyes(Eyes.Happy);
                ConfettiGroup.Visibility = Visibility.Visible;
                if (animate)
                {
                    ConfettiT.BeginAnimation(TranslateTransform.YProperty, Loop(0, 4, 900, reverse: false));
                    ConfettiGroup.BeginAnimation(OpacityProperty, Loop(1, 0.2, 900, reverse: false));
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.8, 320, easing: new SineEase { EasingMode = EasingMode.EaseOut }));
                    StartCheerPaws();
                    if (_isPenguin) StartPenguinWaddle();
                }
                if (_isPenguin) ShowPenguinChirp(true);
                break;
            case MascotMood.Praying:
                // The prayer time: calm closed eyes, a warm tint and the teal reminder bell.
                SetTint(new[] { "#FFF3DC", "#F6DFA8", "#C9A24A", "#66FF7896" }, new[] { "#E8D08A", "#D6B866", "#A8873A", "#66FF7896" });
                ShowEyes(Eyes.Sleepy);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, 1.2, 2400, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.Bored:
                // Lonely (nobody has touched the PC for a long while): a faded body and heavy half-lidded eyes looking down and aside.
                SetTint(new[] { "#EBEBEE", "#D3D4DA", "#A9ABB4", "#40FF7896" }, new[] { "#B3C79F", "#98AE86", "#647D55", "#40FF7896" });
                ShowEyes(Eyes.Lid);
                FaceTransform.X = 1.7;
                FaceTransform.Y = 1.2;
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)) { FillBehavior = FillBehavior.HoldEnd });
                break;
            case MascotMood.Waking:
                // Just woke up: half-lidded eyes, a slow morning stretch, and a friendly wave.
                SetTint(new[] { "#F0EAF7", "#D9CDEA", "#8E7BC4", "#80FF7896" }, new[] { "#A7C58A", "#8BAA70", "#5B7E48", "#80FF7896" });
                ShowEyes(Eyes.Lid);
                if (animate)
                {
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.4, 1500, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, OneShot((0, 1.0), (350, 1.09), (650, 1.09), (950, 1.0)));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, OneShot((0, 1.0), (350, 0.93), (650, 0.93), (950, 1.0)));
                    PerformWave();
                }
                break;
            case MascotMood.Worried:
                // Gaming, but it is going badly (the frame rate fell or the ping is high): drooping eyes, a sweat drop on the side of the head and the
                // matching headset with red lights.
                SetTint(new[] { "#E3E8F2", "#C3CCE0", "#5B6B8C", "#40FF7896" }, new[] { "#9DB8A9", "#7A9A8A", "#3F6656", "#40FF7896" });
                ShowEyes(Eyes.Droop);
                SweatDrop.Visibility = Visibility.Visible;
                ShowHeadset(HeadsetMood.Gaming);
                if (animate)
                {
                    SweatTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, 3, 1000, reverse: false));
                    SweatDrop.BeginAnimation(OpacityProperty, Loop(1, 0.1, 1000, reverse: false));
                }
                break;
            case MascotMood.BreakTime:
                // The break reminder: awake, a slow stretch and the green pause badge (Coffee has the cup).
                SetTint(new[] { "#FBEBD3", "#F3D3A6", "#C98A5B", "#80FF7896" }, new[] { "#F0C27A", "#E3A456", "#B07430", "#80FF7896" });
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.2, 1400, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.Coffee:
                // Resting while you work: awake, a gentle sway and the brown cup badge. No headset, no tint.
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -0.8, 1800, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.Electric:
                // The Stats Battery page: a charged yellow Mochi with star eyes and lightning bolts circling and flickering.
                // Kuro stays charcoal (never yellow): his glow is brighter instead and crackles with the bolts.
                _electricFace = true;
                SetTint(new[] { "#FFF4C2", "#F5D96B", "#C9A227", "#66FFB347" }, new[] { "#F3E7A8", "#DCC45E", "#A88A1E", "#66FFB347" });
                UpdateElectricCrackle();
                ShowEyes(Eyes.None);
                StarEyes.Visibility = BoltOrbit.Visibility = Visibility.Visible;
                if (animate)
                {
                    BoltOrbitRotate.BeginAnimation(RotateTransform.AngleProperty, Loop(0, 360, 2400, reverse: false));
                    BoltA.BeginAnimation(OpacityProperty, Loop(1, 0.35, 300));
                    BoltB.BeginAnimation(OpacityProperty, Loop(0.35, 1, 420));
                    BoltC.BeginAnimation(OpacityProperty, Loop(1, 0.35, 360));
                }
                break;
            case MascotMood.Money:
                // FX with the rate up or flat: coin eyes and a green up arrow badge.
                ShowEyes(Eyes.None);
                CoinEyes.Visibility = Visibility.Visible;
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -0.8, 700, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.MoneyDown:
                // FX with the rate down: the same coin eyes on a cooler body, a red down arrow badge and the body sinking a little.
                SetTint(new[] { "#DCE3EE", "#BCC8DA", "#7D8FAE", "#40FF7896" }, new[] { "#A9B8A0", "#8C9D82", "#5E6E55", "#40FF7896" });
                ShowEyes(Eyes.None);
                CoinEyes.Visibility = Visibility.Visible;
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 0.8, TimeSpan.FromMilliseconds(600)) { FillBehavior = FillBehavior.HoldEnd });
                break;
            case MascotMood.Sunny:
                // Weather, sunny: sunglasses on a warm body and the sun badge.
                SetTint(new[] { "#FFF6E0", "#F5E2B8", "#D9B35C", "#80FF7896" }, new[] { "#F2D98A", "#E5C05E", "#B8902A", "#80FF7896" });
                ShowEyes(Eyes.None);
                Sunglasses.Visibility = Visibility.Visible;
                break;
            case MascotMood.Rainy:
                // Weather, rain: a blue body, rain drops falling at the sides and the umbrella badge.
                SetTint(new[] { "#E3ECF7", "#C3D3EA", "#7F98BD", "#40FF7896" }, new[] { "#A9C1CC", "#8AA6B4", "#5A7786", "#40FF7896" });
                RainGroup.Visibility = Visibility.Visible;
                if (animate)
                {
                    RainT.BeginAnimation(TranslateTransform.YProperty, Loop(0, 5, 900, reverse: false));
                    RainGroup.BeginAnimation(OpacityProperty, Loop(1, 0.1, 900, reverse: false));
                }
                break;
            case MascotMood.Snowy:
                // Weather, snow: a red scarf and the snowflake badge. Pengu always wears his own scarf, so he does not get a second one.
                ScarfGroup.Visibility = _isPenguin ? Visibility.Collapsed : Visibility.Visible;
                if (_isPenguin)
                {
                    // Snow is his weather: happy eyes, a chirp and a flap.
                    ShowEyes(Eyes.Happy);
                    ShowPenguinChirp(true);
                    FlapFlippers();
                }
                break;
            case MascotMood.Cloudy:
                // Weather, cloud or fog (or a clear night): the cloud badge.
                break;
            case MascotMood.Studying:
                // A Pomodoro focus session: half-lidded, concentrating eyes and the red timer badge.
                ShowEyes(Eyes.Lid);
                break;
            case MascotMood.Yawning:
                // Up late: heavy half-lidded eyes and the navy moon badge; a slow, sleepy sway.
                ShowEyes(Eyes.Lid);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, 1, 2600, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.Birthday:
                // The user's birthday: happy eyes and a small party hat all day.
                ShowEyes(Eyes.Happy);
                PartyHat.Visibility = Visibility.Visible;
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.2, 700, easing: new SineEase { EasingMode = EasingMode.EaseOut }));
                break;
            case MascotMood.Meeting:
                // In a calendar meeting: a calm face and the matching headset with a microphone. Still, so it does not distract.
                ShowHeadset(HeadsetMood.Meeting);
                break;
            case MascotMood.Workout:
                // Calendar workout / gym session: determined eyes and the dumbbell badge.
                ShowEyes(Eyes.Determ);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -1.2, 620, easing: new SineEase { EasingMode = EasingMode.EaseOut }));
                break;
            case MascotMood.Eating:
                // Calendar meal / lunch: happy eyes and the fork & knife badge.
                ShowEyes(Eyes.Happy);
                if (animate) BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, -0.8, 1200, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                break;
            case MascotMood.Working:
                // Calendar work block: calm normal eyes and the briefcase badge.
                break;
            case MascotMood.Proud:
                // Every task due today is done: happy eyes and the green tick badge.
                ShowEyes(Eyes.Happy);
                break;
            case MascotMood.Drained:
                SetTint(new[] { "#E4E4E8", "#C9C9CF", "#A0A0A8", "#40FF7896" }, new[] { "#9CB08C", "#82976F", "#58694B", "#40FF7896" });
                ShowEyes(Eyes.Droop);
                if (animate)
                {
                    BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, Loop(0, 1.2, 2400, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, Loop(1.02, 1.06, 2400, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                    BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, Loop(0.96, 0.92, 2400, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
                }
                break;
        }
    }

    public void SetThermalAlert(bool isHot)

    {

        SweatDrop.Visibility = isHot ? Visibility.Visible : Visibility.Collapsed;

    }



    public bool PetOnClick { get; set; } = true;

    private void Mascot_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

    {

        if (PetOnClick) PetMochi();

    }



    // Hovering over Mochi: a short happy glance and a tiny hop, at most every 20 seconds, only on the plain idle faces (a petting
    // click, a sleeping or a busy face keeps its own reaction) and only with animations on.
    private static readonly TimeSpan GlanceEvery = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan HoverPerkEvery = TimeSpan.FromSeconds(3);
    private DateTime _lastGlance;
    private DateTime _lastHoverPerk;
    private System.Windows.Threading.DispatcherTimer? _glanceTimer;

    /// <summary>Updated by MainViewModel.OnMochiPetted before PetMochi plays its reaction.</summary>
    public static MochiDock.Core.PetWarmth CurrentPetWarmth { get; set; } = MochiDock.Core.PetWarmth.Normal;

    private void Mascot_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var now = DateTime.UtcNow;
        if (!AnimationsEnabled || _spinning || IsStill(Mood) || Mood == MascotMood.Sleeping) return;
        if (now - _lastGlance >= GlanceEvery && Mood is (MascotMood.Idle or MascotMood.Waiting))
        {
            _lastGlance = now;
            _lastHoverPerk = now;
            LeftPillEye.Visibility = RightPillEye.Visibility = Visibility.Collapsed;
            LeftHappyEye.Visibility = RightHappyEye.Visibility = Visibility.Visible;
            BodyBounceTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -1.6, TimeSpan.FromMilliseconds(160)) { AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
            PerformWave();
            var glancing = Mood;
            _glanceTimer?.Stop();
            _glanceTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _glanceTimer.Tick += (_, _) =>
            {
                _glanceTimer?.Stop();
                if (!_spinning && Mood == glancing) ApplyMood(Mood);   // back to the face he had; a face change meanwhile already redrew him
            };
            _glanceTimer.Start();
            return;
        }
        if (now - _lastHoverPerk >= HoverPerkEvery && MascotHabits.CanAct(Mood))
        {
            _lastHoverPerk = now;
            BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleXProperty, OneShot((0, 1.0), (80, 1.045), (180, 1.0)));
            BodyScaleTransform?.BeginAnimation(ScaleTransform.ScaleYProperty, OneShot((0, 1.0), (80, 0.955), (180, 1.0)));
            double side = _curX >= 0 ? 1 : -1;
            HabitTiltTransform?.BeginAnimation(RotateTransform.AngleProperty, OneShot((0, 0.0), (100, 3.5 * side), (260, 0.0)));
        }
    }

    /// <summary>Tilts the mascot while the desktop companion is being dragged (0 to release).</summary>
    public void SetDragTilt(double angle)
    {
        if (HabitTiltTransform == null) return;
        if (!AnimationsEnabled || angle == 0)
        {
            HabitTiltTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            HabitTiltTransform.Angle = 0;
            return;
        }
        HabitTiltTransform.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(angle, TimeSpan.FromMilliseconds(90)) { EasingFunction = MotionTokens.EaseOut });
    }

    /// <summary>Soft landing squish when the desktop companion is dropped after a drag.</summary>
    public void PlayDropSquish()
    {
        if (!AnimationsEnabled || !IsVisible || _spinning || BodyScaleTransform == null) return;
        var ease = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 5 };
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.16, 1.0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.84, 1.0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    public void PetMochi()

    {

        // Report the click first: the view model counts clicks and may turn Mochi dizzy right now.
        AnyMochiPetted?.Invoke();
        if (Mood == MascotMood.Dizzy) { WobbleDizzy(); return; }
        // Interactive Petting reaction: Coucou love sound + Happy squint eye arcs + elastic squish spring!

        SoundService.PlayPetSound();
        if (_isCat) CatPet();
        if (_isPenguin) { ShowPenguinChirp(true); FlickScarf(); FlapFlippers(); }
        if (_isShiba) FlickEar(ShibaEarLeftRotate, -1, both: true);
        if (_isKuma) FlickEar(KumaEarLeftRotate, -1, both: true);
        if (_isUsagi) WiggleUsagiEars();
        PulsePetBlush();

        LeftPillEye.Visibility = Visibility.Collapsed;

        RightPillEye.Visibility = Visibility.Collapsed;

        LeftHappyEye.Visibility = Visibility.Visible;

        RightHappyEye.Visibility = Visibility.Visible;



        if (!AnimationsEnabled) return;

        var ease = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 4 };
        bool delighted = CurrentPetWarmth == MochiDock.Core.PetWarmth.Delighted;
        bool almostDizzy = CurrentPetWarmth == MochiDock.Core.PetWarmth.AlmostDizzy;
        double sx = delighted ? 1.36 : 1.30;
        double sy = delighted ? 0.62 : 0.68;

        var squishX = new DoubleAnimation(sx, 1.0, TimeSpan.FromMilliseconds(450)) { EasingFunction = ease };

        var squishY = new DoubleAnimation(sy, 1.0, TimeSpan.FromMilliseconds(450)) { EasingFunction = ease };
        if (almostDizzy && HabitTiltTransform != null)
            HabitTiltTransform.BeginAnimation(RotateTransform.AngleProperty, OneShot((0, 0.0), (70, -7.0), (160, 7.0), (250, -4.0), (340, 0.0)));



        squishX.Completed += (s, e) =>

        {

            if (_spinning) return;   // the turn puts the face on when it comes round
            if (IsExtraMood(Mood)) { ApplyMood(Mood); return; }
            if (Mood != MascotMood.Music && Mood != MascotMood.Sleeping && !IsStill(Mood))

            {

                ApplyMood(Mood);   // back to the eyes of the face he wears (wide, glancing or plain)

            }

        };



        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, squishX);

        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, squishY);



        // Spawn Floating Heart Animation

        if (FloatingHeart != null && HeartTranslate != null)

        {

            var heartFade = new DoubleAnimationUsingKeyFrames();

            heartFade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));

            heartFade.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));

            heartFade.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450))));

            heartFade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(750))));



            var heartRise = new DoubleAnimation(-4, -22, TimeSpan.FromMilliseconds(750))

            {

                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

            };



            FloatingHeart.BeginAnimation(UIElement.OpacityProperty, heartFade);

            HeartTranslate.BeginAnimation(TranslateTransform.YProperty, heartRise);

        }

    }


    public enum MascotTheme { Default, Matcha, Hojicha, KuroNight, Penguin }

    /// <summary>The theme the app is using; set by ThemeService so a Mochi created later starts with the right body. Setting it clears <see cref="CurrentKind"/> back to Auto.</summary>
    public static MascotTheme CurrentTheme { get => _currentTheme; set { _currentTheme = value; _currentKind = null; } }
    private static MascotTheme _currentTheme;
    private static MochiDock.Core.MascotKind? _currentKind;

    /// <summary>Who a mascot created later is (ThemeService sets it after the theme; until then Auto: Kuro in KuroNight, Mochi elsewhere).</summary>
    public static MochiDock.Core.MascotKind CurrentKind
    {
        get => _currentKind ?? MochiDock.Core.MascotChoice.Resolve(MochiDock.Core.MascotChoice.Auto, ThemeNameOf(_currentTheme));
        set => _currentKind = value;
    }

    /// <summary>The Mascot setting (Auto, Mochi, Kuro or Shiro), set by the view model; ThemeService resolves it against the theme.</summary>
    public static string CurrentChoice { get; set; } = MochiDock.Core.MascotChoice.Auto;

    private static MochiDock.Core.MascotBadgeStyle _currentBadgeStyle = MochiDock.Core.MascotBadgeStyle.Charm;
    internal static event Action? BadgeStyleChanged;

    /// <summary>The Mascot status badge style (Charm, Bubble, Sticker or Off), set by the view model from settings.</summary>
    public static MochiDock.Core.MascotBadgeStyle CurrentBadgeStyle
    {
        get => _currentBadgeStyle;
        set
        {
            if (_currentBadgeStyle == value) return;
            _currentBadgeStyle = value;
            BadgeStyleChanged?.Invoke();
        }
    }

    private void OnBadgeStyleChanged() => ApplyBadge(Mood);

    private static bool _currentShowCatMouth = true;
    private static Dictionary<string, bool> _currentMascotMouths = new(StringComparer.OrdinalIgnoreCase);
    internal static event Action? CatMouthChanged;

    /// <summary>Whether the cat mascots (Kuro and Shiro) draw the tiny nose and :3 mouth; changing it updates every mascot immediately.</summary>
    public static bool CurrentShowCatMouth
    {
        get => _currentShowCatMouth;
        set
        {
            if (_currentShowCatMouth == value) return;
            _currentShowCatMouth = value;
            CatMouthChanged?.Invoke();
        }
    }

    /// <summary>Independent per-mascot mouth/beak overrides; setting it updates every mascot immediately.</summary>
    public static IReadOnlyDictionary<string, bool> CurrentMascotMouths
    {
        get => _currentMascotMouths;
        set
        {
            _currentMascotMouths = MochiDock.Core.MascotMouthPolicy.Normalize(value);
            CatMouthChanged?.Invoke();
        }
    }

    private void OnCatMouthChanged() => ApplyCatParts();

    /// <summary>Whether this MascotControl draws the small corner badge itself (false when paired with a side MascotStatusBadge).</summary>
    public bool ShowCornerBadge { get; set; } = true;

    /// <summary>Optional per-instance badge style override (used by the Settings live preview).</summary>
    public MochiDock.Core.MascotBadgeStyle? BadgeStyleOverride { get; set; }

    /// <summary>Optional per-instance mascot kind override (used by the Settings mascot gallery).</summary>
    public MochiDock.Core.MascotKind? KindOverride { get; set; }

    /// <summary>Disables the transformation spin animation on this control (used by Settings previews).</summary>
    public bool DisableSpin { get; set; }

    /// <summary>Kept for the render harnesses: true means Matcha, false Default.</summary>
    public static bool CurrentIsMatcha
    {
        get => CurrentTheme == MascotTheme.Matcha;
        set => CurrentTheme = value ? MascotTheme.Matcha : MascotTheme.Default;
    }

    private MascotTheme _theme = CurrentTheme;
    // The mascot decides the body colours, not the theme: Matcha Mochi is green and Hojicha Mochi tan on every theme. The theme (_theme) only
    // gives the ground, which matters for the rim on Matcha and for grey Mochi's headset on Kuro Night.
    private bool _isMatcha => _kind == MochiDock.Core.MascotKind.MatchaMochi;
    private bool _isHojicha => _kind == MochiDock.Core.MascotKind.HojichaMochi;
    private bool _isPenguin => _kind == MochiDock.Core.MascotKind.PenguinMochi;

    // Who is drawn (the theme above is only the palette): Mochi, Kuro (the black electric cat) or Shiro (the white cat).
    private MochiDock.Core.MascotKind _kind = CurrentKind;
    private bool _isKuro => _kind == MochiDock.Core.MascotKind.Kuro;
    private bool _isShiro => _kind == MochiDock.Core.MascotKind.Shiro;
    private bool _isCat => _kind is MochiDock.Core.MascotKind.Kuro or MochiDock.Core.MascotKind.Shiro;
    private bool _isUsagi => _kind == MochiDock.Core.MascotKind.Usagi;
    private bool _isShiba => _kind == MochiDock.Core.MascotKind.Shiba;
    private bool _isKuma => _kind == MochiDock.Core.MascotKind.Kuma;
    private bool _isEyesOnly => _kind == MochiDock.Core.MascotKind.EyesOnly;
    private bool _hasPaws => !_isPenguin && !_isEyesOnly;
    private bool _hasEars => _isCat || _isUsagi || _isShiba || _isKuma;

    // Hojicha's roasted kinako-tan body, worn instead of the neutral (grey-white) faces; the cheek colour is kept.
    private static readonly string[] HojichaBody = { "#E9D3B4", "#CFAF86", "#B08A60" };

    /// <summary>
    /// Picks the body tint for the theme: the faces that are neutral in colour have their own Matcha tint, so they do not turn grey
    /// on the green theme. Hojicha wears the normal faces, with the neutral ones in its tan body.
    /// </summary>
    private void SetTint(string[] normal, string[] matcha, bool animate = true)
    {
        var tint = _isMatcha ? matcha : normal;   // Matcha Mochi has his own tints; grey Mochi and the cats use the normal ones
        // The faces Matcha shows in its plain green body are Hojicha's plain tan body; faces with a tint of their own keep it.
        if (_isHojicha && string.Equals(matcha[0], MatchaBodyTop, StringComparison.OrdinalIgnoreCase))
            tint = new[] { HojichaBody[0], HojichaBody[1], HojichaBody[2], normal[3] };
        SetTint(tint[0], tint[1], tint[2], tint[3], animate);
    }

    private const string MatchaBodyTop = "#85B957";

    // The resting body of the theme (every mood starts from it).
    private void SetThemeBaseTint() =>
        SetTint(new[] { "#EDEDEF", "#C4C5CA", "#B8B9C0", "#73FF7896" }, new[] { "#85B957", "#54863B", "#365D2A", "#73FF7896" }, animate: false);

    // ---- Kuro: the KuroNight form of Mochi (the same squircle body with ears, a tail, light face ink and a glow in place of the shadow) ----

    private bool _electricFace;           // the Electric face: a brighter, crackling glow

    /// <summary>
    /// Shows or hides the ears and the tail (Kuro and Shiro), sets the light face ink and the glow for Kuro and puts the black shadow
    /// back for Mochi and Shiro. Inner ears and the tail spark take the cat's colours.
    /// </summary>
    private void ApplyCatParts()
    {
        if (KuroEars == null || KuroTail == null) return;
        bool kuro = _isKuro, cat = _isCat, penguin = _isPenguin, usagi = _isUsagi, shiba = _isShiba, kuma = _isKuma, eyesOnly = _isEyesOnly;
        bool showMouth = MochiDock.Core.MascotMouthPolicy.ShouldShow(_kind, _currentShowCatMouth, _currentMascotMouths);
        KuroEars.Visibility = KuroTail.Visibility = CatOutlineLayer.Visibility = CatFaceFeatures.Visibility = cat ? Visibility.Visible : Visibility.Collapsed;
        if (PenguinFaceLayer != null) PenguinFaceLayer.Visibility = penguin ? Visibility.Visible : Visibility.Collapsed;
        if (PenguinBeak != null) PenguinBeak.Visibility = penguin && showMouth ? Visibility.Visible : Visibility.Collapsed;
        if (PenguinBeakSmall != null) PenguinBeakSmall.Visibility = penguin && !showMouth ? Visibility.Visible : Visibility.Collapsed;   // never beakless
        if (PenguinWings != null) PenguinWings.Visibility = penguin ? Visibility.Visible : Visibility.Collapsed;
        if (PenguinScarf != null) PenguinScarf.Visibility = penguin ? Visibility.Visible : Visibility.Collapsed;
        if (UsagiEars != null) UsagiEars.Visibility = usagi ? Visibility.Visible : Visibility.Collapsed;
        if (UsagiFaceFeatures != null) UsagiFaceFeatures.Visibility = usagi && showMouth ? Visibility.Visible : Visibility.Collapsed;
        if (ShibaEars != null) ShibaEars.Visibility = shiba ? Visibility.Visible : Visibility.Collapsed;
        if (ShibaFaceLayer != null) ShibaFaceLayer.Visibility = shiba ? Visibility.Visible : Visibility.Collapsed;
        if (ShibaFaceFeatures != null) ShibaFaceFeatures.Visibility = shiba ? Visibility.Visible : Visibility.Collapsed;
        if (ShibaMouthGroup != null) ShibaMouthGroup.Visibility = shiba && showMouth ? Visibility.Visible : Visibility.Collapsed;
        if (KumaEars != null) KumaEars.Visibility = kuma ? Visibility.Visible : Visibility.Collapsed;
        if (KumaFaceFeatures != null) KumaFaceFeatures.Visibility = kuma && showMouth ? Visibility.Visible : Visibility.Collapsed;
        if (FaceGrid != null) FaceGrid.Margin = new Thickness(0, -1, 0, 0);
        // Pengu used to be drawn 8% larger so his dark hood did not look small; his flippers, tuft and ice glow now carry his size, and the
        // flippers already reach about as far out as the scaled body did.
        if (OpticalScaleTransform != null) OpticalScaleTransform.ScaleX = OpticalScaleTransform.ScaleY = eyesOnly ? 1.32 : 1.0;
        MochiBodyBorder.Background = eyesOnly ? System.Windows.Media.Brushes.Transparent : MochiBodyGradient;
        LeftCheek.Visibility = RightCheek.Visibility = eyesOnly ? Visibility.Collapsed : Visibility.Visible;
        var mouthVis = cat && showMouth ? Visibility.Visible : Visibility.Collapsed;
        CatMouth.Visibility = CatNose.Visibility = mouthVis;
        BodyGlow.Visibility = _kuroGlows ? Visibility.Visible : Visibility.Collapsed;
        InnerEarLeft.Fill = InnerEarRight.Fill = Ink(kuro ? "#FFD43B" : "#F58FA8");
        InnerEarLeft.Opacity = InnerEarRight.Opacity = kuro ? 0.55 : 0.92;
        CatNose.Fill = Ink(kuro ? "#FFD43B" : "#F08CA4");
        CatNose.Opacity = kuro ? 0.85 : 0.95;
        CatWhiskers.Opacity = kuro ? 0.52 : 0.62;
        // The light-bodied mascots need a firmer rim on Matcha's light ground (a thin line is only a fraction of a pixel at the capsule size).
        double rim = MochiDock.Core.MascotRim.Thickness(_kind, ThemeName);
        MochiBodyBorder.BorderThickness = new Thickness(cat || eyesOnly ? 0 : rim);
        // One outline: CatOutline (head), the two ear outlines and the tail (round joins and caps). WPF layout rounding stays off for cats so CatOutline aligns smoothly.
        MochiBodyBorder.UseLayoutRounding = MochiBodyBorder.SnapsToDevicePixels = !_isCat;
        CatOutline.StrokeThickness = CatEarOutlineLeft.StrokeThickness = CatEarOutlineRight.StrokeThickness = TailShape.StrokeThickness = rim;
        if (UsagiEarLeft != null && UsagiEarRight != null) UsagiEarLeft.StrokeThickness = UsagiEarRight.StrokeThickness = rim;
        if (ShibaEarLeft != null && ShibaEarRight != null) ShibaEarLeft.StrokeThickness = ShibaEarRight.StrokeThickness = rim;
        if (KumaEarLeft != null && KumaEarRight != null) KumaEarLeft.StrokeThickness = KumaEarRight.StrokeThickness = rim;
        if (PenguFlipperLeft != null) PenguFlipperLeft.StrokeThickness = PenguFlipperRight.StrokeThickness = PenguTuft.StrokeThickness = rim;
        if (!_kuroGlows)
        {
            if (_isShiro && !_onLightGround)
            {
                // Subtle cool-white halo on dark docks so Shiro's pointed ears and tail pop as clearly as Kuro's.
                var halo = System.Windows.Media.Color.FromRgb(0xB8, 0xDC, 0xFF);
                UseShadow(EarGlow, halo, 3.5, 0, 0.42);
                UseShadow(TailGlow, halo, 3.5, 0, 0.42);
            }
            else
            {
                // Mochi's and Shiro's ears and tail on Matcha keep the black shadow, and so do Kuro's on the light ground
                UseShadow(EarGlow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
                UseShadow(TailGlow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
            }
        }
        // Pengu's own eyes: rounder ovals (4.8 x 6.2 instead of the 4.8 x 7.2 pill) with a catchlight, glossy and baby-like; the others keep the pill.
        // Never wider than the 4.8 eye slot: a wider eye is pinned to the slot's left edge instead of centred, and the face goes off-centre.
        foreach (var pill in new[] { LeftPillEye, RightPillEye })
        {
            pill.Height = penguin ? 6.2 : 7.2;
            pill.RadiusX = pill.RadiusY = 2.4;
        }
        LeftPillShine.Visibility = RightPillShine.Visibility = penguin && LeftPillEye.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        Resources["MascotEyeBrush"] = Ink(eyesOnly ? (_onLightGround ? "#1A1412" : "#F4F4F6") : kuro ? "#FFD43B" : penguin ? "#20232B" : "#1A1412");
        Resources["MascotInkBrush"] = Ink(eyesOnly ? (_onLightGround ? "#1A1412" : "#F4F4F6") : kuro ? "#F3EEDC" : penguin ? "#20232B" : "#1A1412");
        Resources["MascotSleepyBrush"] = Ink(eyesOnly ? (_onLightGround ? "#2C2422" : "#D0D0D8") : kuro ? "#D9B433" : penguin ? "#383E4C" : "#2C2422");
        BodySheen.Opacity = eyesOnly ? 0 : kuro ? 0.3 : penguin ? 0.55 : kuma ? 0.45 : 1;
        // Kuro's glow replaces the black drop shadow on the dark grounds (its colour comes with the face, ApplyKuroLook); on the light ground he
        // keeps the soft black shadow like the others. Pengu is the frost penguin: an ice-blue halo round the body, the flippers and the tuft on
        // the dark docks (PenguIce), the black shadow on the light ground.
        if (eyesOnly || _kuroGlows)
            UseShadow(BodyShadow, System.Windows.Media.Colors.Black, 4, 1, 0);
        else if (penguin && !_onLightGround)
            UseShadow(BodyShadow, PenguIce, 4.5, 0, 0.5);
        else
            UseShadow(BodyShadow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
        if (PenguGlow != null)
        {
            if (_onLightGround) UseShadow(PenguGlow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
            else UseShadow(PenguGlow, PenguIce, 4.5, 0, 0.5);
        }
        ApplyLowResourceEffects();
        if (!cat) TailSwayRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        if (!penguin) { StopPenguinExtras(); StopScarfSway(); }
        StopHabits();
        if (!usagi) StopUsagiEarWiggle();
        ApplyHeadset(HeadsetMood.Music);   // the band moves in front of or behind the ears with the mascot; the face adds its marks later
        UpdateAccessory();                 // its place depends on the ears
    }

    private static void UseShadow(System.Windows.Media.Effects.DropShadowEffect fx, System.Windows.Media.Color color, double blur, double depth, double opacity)
    {
        fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, null);
        fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, null);
        fx.Color = color;
        fx.BlurRadius = blur;
        fx.ShadowDepth = depth;
        fx.Opacity = opacity;
    }

    // The rim, the glow, the ears and the tail for one face (the body itself is charcoal for every face). The glow sits on BodyGlow, not on the body.
    private void ApplyKuroLook(KuroTint k)
    {
        var rim = Ink(k.Rim);
        var body = Ink(k.BodyTop);
        MochiBodyBorder.BorderBrush = rim;
        LeftCheek.Fill = RightCheek.Fill = System.Windows.Media.Brushes.Transparent;   // a black cat has no pink cheeks
        if (_kuroGlows)
        {
            var glow = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_electricFace ? MochiDock.Core.MascotTint.ElectricYellow : k.Glow);
            double blur = _electricFace ? 8 : 5, opacity = _electricFace ? 0.95 : 0.55;
            UseShadow(BodyGlowFx, glow, blur, 0, opacity);
            UseShadow(EarGlow, glow, blur, 0, opacity);
            UseShadow(TailGlow, glow, blur, 0, opacity);
        }
        else
        {
            // The light ground: no glow, the same soft black shadow as the other mascots.
            UseShadow(BodyGlowFx, System.Windows.Media.Colors.Black, 0, 0, 0);
            UseShadow(EarGlow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
            UseShadow(TailGlow, System.Windows.Media.Colors.Black, 4, 1, 0.25);
        }
        EarLeft.Fill = EarRight.Fill = body;
        TailShape.Fill = body;
        CatOutline.Stroke = CatEarOutlineLeft.Stroke = CatEarOutlineRight.Stroke = TailShape.Stroke = rim;
        ApplyLowResourceEffects();
    }

    // ---- Kuro, the electric cat: his glow and rim crackle like static ----

    // One burst of static (about 0.35 s): the glow round body, ears and tail jumps bright, drops and jumps again before settling, and the
    // outline flickers with it, so it reads on the light Matcha ground too, where he has no glow. With loop, it repeats every 1.2 s
    // (the Electric face). A habit (MascotHabit.StaticCrackle), on every pet, and continuous while the Electric face is worn.
    private void CrackleGlow(bool loop = false)
    {
        if (!_isKuro || !AnimationsEnabled || !IsVisible || MotionPause.IsLowResource) return;
        int end = loop ? 1200 : 350;
        if (_kuroGlows)
        {
            foreach (var fx in new[] { BodyGlowFx, EarGlow, TailGlow })
            {
                double o = fx.Opacity, b = fx.BlurRadius;
                var opacity = OneShot((0, o), (50, 1.0), (110, 0.25), (170, 0.95), (240, 0.4), (350, o), (end, o));
                var blur = OneShot((0, b), (50, b + 4), (110, b), (170, b + 4), (350, b), (end, b));
                if (loop) { MotionTokens.Endless(opacity); MotionTokens.Endless(blur); }
                fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, opacity);
                fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, blur);
            }
        }
        var rim = OneShot((0, 1.0), (50, 1.0), (110, 0.55), (170, 1.0), (240, 0.7), (350, 1.0), (end, 1.0));
        if (loop) MotionTokens.Endless(rim);
        CatOutlineLayer.BeginAnimation(OpacityProperty, rim);
    }

    // Stops the crackle; the glow's resting values come back with the face's own look (ApplyKuroLook).
    private void StopCrackle()
    {
        foreach (var fx in new[] { BodyGlowFx, EarGlow, TailGlow })
        {
            fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, null);
            fx.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, null);
        }
        CatOutlineLayer.BeginAnimation(OpacityProperty, null);
        CatOutlineLayer.Opacity = 1;
    }

    // The Electric face crackles on and on while it is worn and the control is shown; hidden, it rests (nothing renders).
    private void UpdateElectricCrackle()
    {
        if (!_isKuro) return;
        if (_electricFace && AnimationsEnabled && IsLoaded && IsVisible) CrackleGlow(loop: true);
        else if (_electricFace) StopCrackle();
    }

    // One slow sway of the tail from the hip, about 1.4 seconds; the animation stops by itself (FillBehavior.Stop).
    private void SwayTail()
    {
        var sway = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, angle) in new[] { (0, 0.0), (350, -8.0), (800, 5.0), (1150, -3.0), (1400, 0.0) })
            sway.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        TailSwayRotate.BeginAnimation(RotateTransform.AngleProperty, sway);
    }

    // The cats' music note: it fades in at the side of the head, drifts up with a slight sway and fades out, every 1.6 seconds. With
    // animations off (or not shown) it stays still halfway up, fully visible, so the face still says "music".
    private static readonly TimeSpan NoteCycle = TimeSpan.FromMilliseconds(1600);
    private const double NoteStartX = -2, NoteStartY = 5, NoteRise = 6.5;   // the note (9.5 tall) stays inside the capsule's room above the head

    private void StartMusicNote()
    {
        StopMusicNote();
        StopPenguinExtras();
        StopUsagiEarWiggle();
        MusicNoteGlyph.Fill = Ink(MochiDock.Core.MascotNote.InkFor(ThemeName));
        MusicNote.Visibility = Visibility.Visible;
        if (!AnimationsEnabled || !IsLoaded || !IsVisible)
        {
            NoteDrift.X = NoteStartX - 1; NoteDrift.Y = NoteStartY - NoteRise / 2; MusicNote.Opacity = 1;
            return;
        }
        var ease = new SineEase { EasingMode = EasingMode.EaseOut };
        NoteDrift.BeginAnimation(TranslateTransform.YProperty, MotionTokens.Endless(new DoubleAnimation(NoteStartY, NoteStartY - NoteRise, NoteCycle) { EasingFunction = ease }));
        var sway = MotionTokens.Endless(new DoubleAnimationUsingKeyFrames { Duration = NoteCycle });
        foreach (var (ms, x) in new[] { (0, NoteStartX), (500, NoteStartX - 1.2), (1100, NoteStartX - 0.4), (1600, NoteStartX - 1.8) })
            sway.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        NoteDrift.BeginAnimation(TranslateTransform.XProperty, sway);
        var fade = MotionTokens.Endless(new DoubleAnimationUsingKeyFrames { Duration = NoteCycle });
        foreach (var (ms, o) in new[] { (0, 0.0), (150, 1.0), (1200, 1.0), (1600, 0.0) })
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(o, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        MusicNote.BeginAnimation(OpacityProperty, fade);
    }

    private void StopMusicNote()
    {
        NoteDrift.BeginAnimation(TranslateTransform.XProperty, null);
        NoteDrift.BeginAnimation(TranslateTransform.YProperty, null);
        MusicNote.BeginAnimation(OpacityProperty, null);
        NoteDrift.X = NoteStartX; NoteDrift.Y = NoteStartY; MusicNote.Opacity = 1;
    }

    // Pengu's personality pack: happy chirp beak + gentle waddle tilt; Usagi ear wiggle + shared petting blush pulse.
    private void ShowPenguinChirp(bool open)
    {
        if (PenguinBeakOpen != null) PenguinBeakOpen.Visibility = open && _isPenguin ? Visibility.Visible : Visibility.Collapsed;
    }

    // Pengu's waddle (Music, Cheering): a weight shift from foot to foot, about one step every half second, pivoting near the bottom of the body
    // with a short rest on each foot. It used to be a fast symmetric +-4 degree rock every 380 ms, which read as shaking rather than walking.
    private void StartPenguinWaddle()
    {
        if (!_isPenguin || !AnimationsEnabled || !IsVisible || BodyTiltTransform == null) return;
        BodyTiltTransform.CenterY = 9;   // relative to the body's centre: near the bottom edge, where a penguin's feet would be
        var waddle = MotionTokens.Endless(new DoubleAnimationUsingKeyFrames());
        foreach (var (ms, angle) in new[] { (0, -3.5), (110, -3.5), (520, 3.5), (630, 3.5), (1040, -3.5) })
            waddle.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        BodyTiltTransform.BeginAnimation(RotateTransform.AngleProperty, waddle);
    }

    private void StopPenguinExtras()
    {
        ShowPenguinChirp(false);
        if (BodyTiltTransform != null)
        {
            BodyTiltTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            BodyTiltTransform.Angle = 0;
            BodyTiltTransform.CenterY = 0;
        }
        if (PenguFlipperLeftRotate != null)
        {
            foreach (var flipper in new[] { PenguFlipperLeftRotate, PenguFlipperRightRotate })
            {
                flipper.BeginAnimation(RotateTransform.AngleProperty, null);
                flipper.Angle = 0;
            }
        }
    }

    // Pengu the frost penguin: the ice glow, his rim, and the scarf end that moves like Kuro's tail (one-shot animations, never a loop).
    private static readonly System.Windows.Media.Color PenguIce = System.Windows.Media.Color.FromRgb(0x8E, 0xD6, 0xF7);
    private const string PenguIceRim = "#A9DDF5";

    // One slow sway of the scarf end from the knot (about 1.5 s).
    private void SwayScarf()
    {
        if (ScarfSwayRotate == null) return;
        var sway = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, angle) in new[] { (0, 0.0), (380, 9.0), (850, -6.0), (1200, 3.0), (1500, 0.0) })
            sway.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        ScarfSwayRotate.BeginAnimation(RotateTransform.AngleProperty, sway);
    }

    // Petting Pengu: a quick flick of the scarf end (about 0.45 s).
    private void FlickScarf()
    {
        if (!AnimationsEnabled || !IsVisible || ScarfSwayRotate == null) return;
        var flick = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, angle) in new[] { (0, 0.0), (120, 16.0), (300, -7.0), (450, 0.0) })
            flick.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        ScarfSwayRotate.BeginAnimation(RotateTransform.AngleProperty, flick);
    }

    private void StopScarfSway()
    {
        if (ScarfSwayRotate == null) return;
        ScarfSwayRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        ScarfSwayRotate.Angle = 0;
    }

    // ---- Idle habits (MascotHabits): one short, one-shot movement each, never a loop ----

    private static DoubleAnimationUsingKeyFrames OneShot(params (int Ms, double Value)[] frames)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, value) in frames)
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        return animation;
    }

    private void PerformHabit(MochiDock.Core.MascotHabit habit)
    {
        switch (habit)
        {
            case MochiDock.Core.MascotHabit.FlipperFlap: if (_isPenguin) FlapFlippers(); break;
            case MochiDock.Core.MascotHabit.HeadTilt: TiltHead(); break;
            case MochiDock.Core.MascotHabit.Hop: if (_isPenguin) Hop(); break;
            case MochiDock.Core.MascotHabit.EarFlop: if (_isUsagi) FlopUsagiEar(); break;
            case MochiDock.Core.MascotHabit.NoseTwitch: if (_isUsagi) TwitchUsagiNose(); break;
            case MochiDock.Core.MascotHabit.EarFlick:
                if (_isShiba) FlickEar(_random.Next(2) == 0 ? ShibaEarLeftRotate : ShibaEarRightRotate, _random.Next(2) == 0 ? -1 : 1);
                else if (_isCat) FlickCatEar();
                break;
            case MochiDock.Core.MascotHabit.StaticCrackle: if (_isKuro && !_electricFace) CrackleGlow(); break;
            case MochiDock.Core.MascotHabit.EarTwitch: if (_isKuma) FlickEar(_random.Next(2) == 0 ? KumaEarLeftRotate : KumaEarRightRotate, _random.Next(2) == 0 ? -1 : 1, small: true); break;
            case MochiDock.Core.MascotHabit.SoftBreathe: SoftBreathe(); break;
            case MochiDock.Core.MascotHabit.DoubleBlink: PerformDoubleBlink(); break;
            case MochiDock.Core.MascotHabit.Wave: PerformWave(); break;
        }
    }

    // Pop-out right paw waves twice (about 0.75 s), then tucks away.
    private void PerformWave()
    {
        if (!_hasPaws || !AnimationsEnabled || !IsVisible || _spinning || PawLayer == null || RightPaw == null || RightPawRotate == null || RightPawShift == null) return;
        SyncPawColors();
        PawLayer.Visibility = Visibility.Visible;
        LeftPaw.Visibility = Visibility.Collapsed;
        RightPaw.Visibility = Visibility.Visible;
        var wave = OneShot((0, 0.0), (140, -32.0), (280, -8.0), (430, -30.0), (580, -6.0), (740, 0.0));
        wave.Completed += (_, _) =>
        {
            if (Mood is not (MascotMood.Music or MascotMood.Cheering or MascotMood.Victory))
                StopPaws();
        };
        RightPawRotate.BeginAnimation(RotateTransform.AngleProperty, wave);
        RightPawShift.BeginAnimation(TranslateTransform.YProperty, OneShot((0, 2.0), (140, -3.0), (580, -3.0), (740, 2.0)));
    }

    // Both stubby paws pop up and bounce during Music, Cheering, and Victory.
    private void StartCheerPaws()
    {
        if (!_hasPaws || !AnimationsEnabled || !IsVisible || PawLayer == null || LeftPaw == null || RightPaw == null) return;
        SyncPawColors();
        PawLayer.Visibility = Visibility.Visible;
        LeftPaw.Visibility = RightPaw.Visibility = Visibility.Visible;
        LeftPawShift.BeginAnimation(TranslateTransform.YProperty, Loop(0, -3.2, 360, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
        RightPawShift.BeginAnimation(TranslateTransform.YProperty, Loop(-3.2, 0, 360, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
        LeftPawRotate.BeginAnimation(RotateTransform.AngleProperty, Loop(18, -10, 360, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
        RightPawRotate.BeginAnimation(RotateTransform.AngleProperty, Loop(-10, 18, 360, easing: new SineEase { EasingMode = EasingMode.EaseInOut }));
    }

    private void SyncPawColors()
    {
        if (LeftPaw == null || RightPaw == null || BodyGradStopTop == null) return;
        var fill = new SolidColorBrush(BodyGradStopTop.Color);
        var stroke = MochiBodyBorder?.BorderBrush ?? Ink("#B8B9C0");
        LeftPaw.Fill = RightPaw.Fill = fill;
        LeftPaw.Stroke = RightPaw.Stroke = stroke;
    }

    private void StopPaws()
    {
        if (PawLayer == null) return;
        PawLayer.Visibility = Visibility.Collapsed;
        LeftPawRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        RightPawRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        LeftPawShift?.BeginAnimation(TranslateTransform.YProperty, null);
        RightPawShift?.BeginAnimation(TranslateTransform.YProperty, null);
        if (LeftPawRotate != null) LeftPawRotate.Angle = 0;
        if (RightPawRotate != null) RightPawRotate.Angle = 0;
        if (LeftPawShift != null) LeftPawShift.Y = 0;
        if (RightPawShift != null) RightPawShift.Y = 0;
    }

    // One-shot calm mochi squish-breathe (about 1.4 s).
    private void SoftBreathe()
    {
        if (!AnimationsEnabled || !IsVisible || _spinning || BodyScaleTransform == null) return;
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, OneShot((0, 1.0), (550, 1.045), (1400, 1.0)));
        BodyScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, OneShot((0, 1.0), (550, 0.955), (1400, 1.0)));
    }

    // Two quick blinks in a row (about 0.36 s).
    private void PerformDoubleBlink()
    {
        if (!AnimationsEnabled || !IsVisible || _spinning) return;
        var blink = OneShot((0, 1.0), (65, 0.08), (130, 1.0), (200, 1.0), (265, 0.08), (340, 1.0));
        LeftEyeBlinkTransform.BeginAnimation(ScaleTransform.ScaleYProperty, blink);
        RightEyeBlinkTransform.BeginAnimation(ScaleTransform.ScaleYProperty, blink);
    }

    // One-shot autonomous look-around when the pointer is still (about 1.8 s).
    private void PerformIdleLookAround()
    {
        if (!AnimationsEnabled || !IsVisible || _spinning || FaceTransform == null) return;
        var (gx, gy) = MascotIdleGaze.PickOffset(_random.NextDouble());
        FaceTransform.BeginAnimation(TranslateTransform.XProperty, OneShot((0, _curX), (280, gx), (1250, gx), (1750, _curX)));
        FaceTransform.BeginAnimation(TranslateTransform.YProperty, OneShot((0, _curY), (280, gy), (1250, gy), (1750, _curY)));
    }

    // Hot Pengu: the flippers swing in against the body and stay there (eased over 0.6 s) until the face changes (StopPenguinExtras).
    private void DroopFlippers()
    {
        if (!_isPenguin || PenguFlipperLeftRotate == null) return;
        if (!AnimationsEnabled) { PenguFlipperLeftRotate.Angle = -16; PenguFlipperRightRotate.Angle = 16; return; }
        var ease = new SineEase { EasingMode = EasingMode.EaseOut };
        PenguFlipperLeftRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, -16, TimeSpan.FromMilliseconds(600)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
        PenguFlipperRightRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 16, TimeSpan.FromMilliseconds(600)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
    }

    // Pengu flaps both flippers twice, out and up from the shoulder (about 0.7 s). Also on a pet and in the cold he loves.
    private void FlapFlippers()
    {
        if (!_isPenguin || !AnimationsEnabled || !IsVisible || PenguFlipperLeftRotate == null) return;
        var frames = new[] { (0, 0.0), (140, 28.0), (280, 4.0), (420, 24.0), (700, 0.0) };
        PenguFlipperLeftRotate.BeginAnimation(RotateTransform.AngleProperty, OneShot(frames));
        PenguFlipperRightRotate.BeginAnimation(RotateTransform.AngleProperty, OneShot(Array.ConvertAll(frames, f => (f.Item1, -f.Item2))));
    }

    // The head tilts to a random side, rests there a moment and comes back (about 1.3 s): curious, not dizzy.
    private void TiltHead()
    {
        if (!AnimationsEnabled || !IsVisible || HabitTiltTransform == null) return;
        double side = _random.Next(2) == 0 ? -1 : 1;
        HabitTiltTransform.BeginAnimation(RotateTransform.AngleProperty, OneShot((0, 0.0), (280, 7 * side), (950, 7 * side), (1300, 0.0)));
    }

    // Pengu hops once in place (about 0.45 s).
    private void Hop()
    {
        if (!AnimationsEnabled || !IsVisible || HabitHopTransform == null) return;
        HabitHopTransform.BeginAnimation(TranslateTransform.YProperty, OneShot((0, 0.0), (90, 0.4), (230, -2.2), (380, 0.0), (450, 0.0)));
    }

    // Usagi lets one ear flop down and springs it back up (about 0.9 s).
    private void FlopUsagiEar()
    {
        if (!AnimationsEnabled || !IsVisible || UsagiEarLeftRotate == null) return;
        bool left = _random.Next(2) == 0;
        double outward = left ? -1 : 1;
        (left ? UsagiEarLeftRotate : UsagiEarRightRotate).BeginAnimation(RotateTransform.AngleProperty,
            OneShot((0, 0.0), (220, 32 * outward), (620, 32 * outward), (760, -6 * outward), (900, 0.0)));
    }

    // Usagi's nose twitches twice (about 0.4 s).
    private void TwitchUsagiNose()
    {
        if (!AnimationsEnabled || !IsVisible || UsagiNoseScale == null) return;
        UsagiNoseScale.BeginAnimation(ScaleTransform.ScaleYProperty, OneShot((0, 1.0), (70, 0.6), (140, 1.15), (210, 0.6), (280, 1.15), (400, 1.0)));
        UsagiNoseScale.BeginAnimation(ScaleTransform.ScaleXProperty, OneShot((0, 1.0), (70, 1.2), (140, 0.95), (210, 1.2), (280, 0.95), (400, 1.0)));
    }

    // One ear flicks from its base (Shiba's quick flick, about 0.35 s; Kuma's smaller twitch). On a pet both ears flick together.
    private void FlickEar(RotateTransform? ear, double direction, bool small = false, bool both = false)
    {
        if (!AnimationsEnabled || !IsVisible || ear == null) return;
        double a = small ? 10 : 16;
        var frames = new[] { (0, 0.0), (90, a * direction), (200, -0.35 * a * direction), (350, 0.0) };
        if (!both) { ear.BeginAnimation(RotateTransform.AngleProperty, OneShot(frames)); return; }
        var (left, right) = _isShiba ? (ShibaEarLeftRotate, ShibaEarRightRotate) : (KumaEarLeftRotate, KumaEarRightRotate);
        left.BeginAnimation(RotateTransform.AngleProperty, OneShot(frames));
        right.BeginAnimation(RotateTransform.AngleProperty, OneShot(Array.ConvertAll(frames, f => (f.Item1, -f.Item2))));
    }

    // A cat flicks one ear: its tip swings outward and back (about 0.35 s). A shear along the ear's base (CatEarLeftSkew / Right), so the
    // ear's stretch of the outline stays joined to the head's.
    private void FlickCatEar()
    {
        if (!AnimationsEnabled || !IsVisible || CatEarLeftSkew == null) return;
        bool left = _random.Next(2) == 0;
        double outward = left ? 1 : -1;   // a positive skew moves the left ear's tip left, outward; the right ear's outward is negative
        (left ? CatEarLeftSkew : CatEarRightSkew).BeginAnimation(SkewTransform.AngleXProperty,
            OneShot((0, 0.0), (90, 16 * outward), (200, -6 * outward), (350, 0.0)));
    }

    // Stops every habit at once (a change of mascot): each one is a one-shot that ends by itself, but a new mascot must not inherit a half-done one.
    private void StopHabits()
    {
        HabitTiltTransform?.BeginAnimation(RotateTransform.AngleProperty, null);
        HabitHopTransform?.BeginAnimation(TranslateTransform.YProperty, null);
        CatEarLeftSkew?.BeginAnimation(SkewTransform.AngleXProperty, null);
        CatEarRightSkew?.BeginAnimation(SkewTransform.AngleXProperty, null);
        foreach (var ear in new[] { ShibaEarLeftRotate, ShibaEarRightRotate, KumaEarLeftRotate, KumaEarRightRotate })
            ear?.BeginAnimation(RotateTransform.AngleProperty, null);
        UsagiNoseScale?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        UsagiNoseScale?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private void WiggleUsagiEars()
    {
        if (!_isUsagi || !AnimationsEnabled || !IsVisible || UsagiEarLeftRotate == null || UsagiEarRightRotate == null) return;
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        var left = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        var right = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, angle) in new[] { (0, 0.0), (100, -14.0), (220, 8.0), (340, -6.0), (460, 0.0) })
        {
            var t = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
            left.KeyFrames.Add(new EasingDoubleKeyFrame(angle, t, ease));
            right.KeyFrames.Add(new EasingDoubleKeyFrame(-angle, t, ease));
        }
        UsagiEarLeftRotate.BeginAnimation(RotateTransform.AngleProperty, left);
        UsagiEarRightRotate.BeginAnimation(RotateTransform.AngleProperty, right);
    }

    private void StopUsagiEarWiggle()
    {
        if (UsagiEarLeftRotate == null || UsagiEarRightRotate == null) return;
        UsagiEarLeftRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        UsagiEarRightRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        UsagiEarLeftRotate.Angle = 0;
        UsagiEarRightRotate.Angle = 0;
    }

    private void PulsePetBlush()
    {
        if (!AnimationsEnabled || !IsVisible || LeftCheek == null || RightCheek == null) return;
        if (_isKuro) return;
        if (_isPenguin || _isShiba)
        {
            var peach = Ink("#78FF9E8A");
            LeftCheek.Fill = RightCheek.Fill = peach;
        }
        var pulse = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(_isPenguin || _isShiba ? 0.0 : 1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(520))));
        pulse.Completed += (_, _) => { if (_isPenguin || _isShiba) LeftCheek.Fill = RightCheek.Fill = System.Windows.Media.Brushes.Transparent; };
        LeftCheek.BeginAnimation(OpacityProperty, pulse);
        RightCheek.BeginAnimation(OpacityProperty, pulse);
    }

    // A quick flick when he is petted, about 0.45 seconds.
    private void FlickTail()
    {
        var flick = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, angle) in new[] { (0, 0.0), (120, -14.0), (300, 6.0), (450, 0.0) })
            flick.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        TailSwayRotate.BeginAnimation(RotateTransform.AngleProperty, flick);
    }

    // Petting a cat: the tail flicks and an ear flicks. Kuro, the electric cat, also crackles with static.
    private void CatPet()
    {
        if (!AnimationsEnabled || !IsVisible) return;
        FlickTail();
        FlickCatEar();
        if (!_isKuro) return;
        if (!_electricFace) CrackleGlow();   // the Electric face already crackles on and on
    }

    /// <summary>Default or Matcha (kept for the render harnesses).</summary>
    public void ApplyTheme(bool isMatcha) => ApplyTheme(isMatcha ? MascotTheme.Matcha : MascotTheme.Default);

    public void ApplyTheme(string theme) => ApplyTheme(ToMascotTheme(theme));

    public static MascotTheme ToMascotTheme(string? theme) => MochiDock.Core.ThemePolicy.Normalize(theme) switch
    {
        MochiDock.Core.ThemePolicy.Matcha => MascotTheme.Matcha,
        MochiDock.Core.ThemePolicy.Hojicha => MascotTheme.Hojicha,
        MochiDock.Core.ThemePolicy.KuroNight => MascotTheme.KuroNight,
        MochiDock.Core.ThemePolicy.Penguin => MascotTheme.Penguin,
        _ => MascotTheme.Default,
    };

    /// <summary>The palette with the mascot Auto would pick (Kuro in KuroNight, Mochi elsewhere); kept for the render harnesses.</summary>
    public void ApplyTheme(MascotTheme theme) =>
        ApplyTheme(theme, MochiDock.Core.MascotChoice.Resolve(MochiDock.Core.MascotChoice.Auto, ThemeNameOf(theme)));

    /// <summary>The palette (theme) and who is drawn (kind) are separate: any mascot works with any theme.</summary>
    public void ApplyTheme(MascotTheme theme, MochiDock.Core.MascotKind kind)
    {
        if (MochiBodyBorder == null || BodyGradStopTop == null || BodyGradStopBottom == null) return;
        _theme = theme;
        bool kindChanged = kind != (_pendingKind ?? _kind);
        // A new mascot (the Mascot picker, or Auto on a theme change) turns into the other one inside the whirlwind, like a new face does;
        // without animations, or while he is not shown, he changes at once.
        if (kindChanged && (_spinning || (SpinEnabled && !DisableSpin && AnimationsEnabled && IsLoaded && IsVisible)))
        {
            _pendingKind = kind;
            if (!_spinning) Spin(Mood);   // the same face comes round on the new mascot
            return;
        }
        if (_spinning)
        {
            // Only the palette changed during a spin: a mascot change still waits for its swap; otherwise the parts follow the palette now.
            if (_pendingKind == null) { _kind = kind; ApplyCatParts(); }
            return;   // the turn applies the face (in the new theme) when it comes round
        }
        _pendingKind = null;
        _kind = kind;
        ApplyCatParts();   // right away: the ears and the tail are not part of a face
        ApplyMood(Mood);   // repaint the face being worn, not only the resting body
    }

    // The mascot a running spin turns into (null when the spin only changes the face).
    private MochiDock.Core.MascotKind? _pendingKind;

    private void ApplyPendingKind()
    {
        if (_pendingKind is not { } kind) return;
        _pendingKind = null;
        _kind = kind;
        ApplyCatParts();
    }

    // -x for the badge's counter-offset (BadgeSteady follows BodyBounceTransform, negated).
    private sealed class NegateConverter : System.Windows.Data.IValueConverter
    {
        public static readonly NegateConverter Instance = new();
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is double d ? -d : 0.0;
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is double d ? -d : 0.0;
    }
}
