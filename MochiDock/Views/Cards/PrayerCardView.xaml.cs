using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Models;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;

namespace MochiDock.Views.Cards;

public partial class PrayerCardView : UserControl
{
    private static readonly double[] Slots = [0.1, 0.3, 0.5, 0.7, 0.9];

    public PrayerCardView()
    {
        InitializeComponent();
        Loaded += PrayerCardView_Loaded;
        IsVisibleChanged += (s, e) => { if (IsVisible) RedrawArc(); };
        Unloaded += (s,e) => { if (_subscribedSchedule != null) _subscribedSchedule.PropertyChanged -= Schedule_PropertyChanged; if (ViewModel != null) { ViewModel.PropertyChanged -= ViewModelChanged; ViewModel.FastingChanged -= OnFastingChanged; } };
        DataContextChanged += PrayerCardView_DataContextChanged;
        MochiDock.Services.ThemeService.RedrawOnThemeChange(this, RedrawArc);   // the arc copies theme brushes when drawn
    }

    private bool _fontMeasureQueued;
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != FontFamilyProperty || CountdownTextBlock == null || _fontMeasureQueued) return;
        _fontMeasureQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            _fontMeasureQueued = false;
            if (!IsLoaded) return;
            MeasureCountdown();
            RedrawArc();
        });
    }

    private void MeasureCountdown(){double widest=0;foreach(char digit in "0123456789"){var probe=new TextBlock{Text=$"{digit}{digit}:{digit}{digit}:{digit}{digit}",FontFamily=CountdownTextBlock.FontFamily,FontSize=30,FontWeight=FontWeights.Medium};System.Windows.Documents.TextElement.SetFontFamily(probe,CountdownTextBlock.FontFamily);probe.Typography.NumeralAlignment=FontNumeralAlignment.Tabular;probe.Measure(new System.Windows.Size(double.PositiveInfinity,double.PositiveInfinity));widest=Math.Max(widest,probe.DesiredSize.Width);}CountdownColumn.Width=new GridLength(Math.Ceiling(widest)+4);}
    private void PrayerCardView_Loaded(object sender, RoutedEventArgs e)
    {
        MeasureCountdown();
        UpdateSoundButtonVisuals();
        if (ViewModel != null) { ViewModel.PropertyChanged -= ViewModelChanged; ViewModel.PropertyChanged += ViewModelChanged; ViewModel.FastingChanged -= OnFastingChanged; ViewModel.FastingChanged += OnFastingChanged; OnFastingChanged(); }
        HookScheduleEvents();
        RedrawArc();
    }

    private void PrayerCardView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        HookScheduleEvents();
        RedrawArc();
    }

    private void ViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if(e.PropertyName == nameof(MainViewModel.CurrentPrayerSchedule)) { HookScheduleEvents(); RedrawArc(); if (LogPanel.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(RefreshLog); }
        if(e.PropertyName == nameof(MainViewModel.EnablePrayerLog)) Dispatcher.BeginInvoke(OnFastingChanged);
        // The sound can also be changed in Advanced Settings (Weather & Prayer): keep the pill in step.
        if(e.PropertyName == nameof(MainViewModel.PrayerSoundMode)) Dispatcher.BeginInvoke(UpdateSoundButtonVisuals);
    }
    private PrayerSchedule? _subscribedSchedule;
    private void HookScheduleEvents()
    {
        if (_subscribedSchedule != null)
        {
            _subscribedSchedule.PropertyChanged -= Schedule_PropertyChanged;
            _subscribedSchedule = null;
        }

        if (ViewModel?.CurrentPrayerSchedule != null)
        {
            _subscribedSchedule = ViewModel.CurrentPrayerSchedule;
            _subscribedSchedule.PropertyChanged += Schedule_PropertyChanged;
        }
    }

    private void Schedule_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PrayerSchedule.SunProgress) ||
            e.PropertyName == nameof(PrayerSchedule.IsDaytime) ||
            e.PropertyName == nameof(PrayerSchedule.NextPrayer) ||
            e.PropertyName == nameof(PrayerSchedule.IsDhuhaActive) ||
            e.PropertyName == nameof(PrayerSchedule.IsAnyPeriodActive) ||
            e.PropertyName == nameof(PrayerSchedule.ActivePeriodName))
        {
            QueueRedrawArc();
        }
    }

    private bool _redrawQueued;

    // Several schedule properties change together each tick; draw once, on the UI thread, without blocking whichever thread raised them.
    private void QueueRedrawArc()
    {
        if (_redrawQueued) return;
        _redrawQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _redrawQueued = false;
            RedrawArc();
            if (LogPanel.Visibility == Visibility.Visible) RefreshLog();   // the next prayer began: it can be ticked now
        });
    }

    private void ArcCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RedrawArc();
    }

    private Point ArcPoint(double position,double width) => new(position*width,MochiDock.Core.PrayerTimeline.Height(position));
    public void RedrawArc()=>RenderSchedule(ViewModel?.CurrentPrayerSchedule);
    public void RenderSchedule(PrayerSchedule? schedule)
    {
        if(ArcCanvas==null||ArcCanvas.ActualWidth<=10)return;
        ArcCanvas.Children.Clear();

        void Unavailable(){var note=new TextBlock{Text="Prayer timeline updating / unavailable",FontSize=11};note.SetResourceReference(TextBlock.ForegroundProperty,"IslandMutedInkBrush");ArcCanvas.Children.Add(note);}
        if(schedule==null||string.IsNullOrEmpty(schedule.TimeZoneId)){Unavailable();return;}
        TimeZoneInfo zone;
        DateTimeOffset start,end;DateTimeOffset[] instants;
        PrayerTimeItem[] prayers=[schedule.Fajr,schedule.Dhuhr,schedule.Asr,schedule.Maghrib,schedule.Isha];
        try
        {
            zone=TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
            start=MochiDock.Core.PrayerTime.At(schedule.Date.Date,zone);
            end=MochiDock.Core.PrayerTime.At(schedule.Date.Date.AddDays(1),zone);
            instants=prayers.Select(p=>MochiDock.Core.PrayerTime.At(schedule.Date.Date.Add(p.Time),zone)).ToArray();
        }
        catch(ArgumentException){Unavailable();return;}
        catch(TimeZoneNotFoundException){Unavailable();return;}
        var progress=MochiDock.Core.PrayerTimeline.Position(schedule.NowUtc,start,end,instants);
        if(!progress.HasValue){Unavailable();return;}
        double here=progress.Value,width=ArcCanvas.ActualWidth;
        Point marker=ArcPoint(here,width);
        var ink=(System.Windows.Media.Brush)FindResource("IslandInkBrush");
        var muted=(System.Windows.Media.Brush)FindResource("IslandMutedInkBrush");
        var accent=(System.Windows.Media.Brush)FindResource("IslandAccentBrush");
        var halo=(System.Windows.Media.Brush)FindResource("IslandAccentSubtleBrush");
        var sunGoldBrush = (System.Windows.Media.Brush)FindResource("IslandWarningBrush"); // solar gold
        double? dhuhaStartPos = schedule.DhuhaStart is { } ds ? MochiDock.Core.PrayerTimeline.Position(ds, start, end, instants) : null;
        double? dhuhaEndPos = schedule.DhuhaEnd is { } de ? MochiDock.Core.PrayerTimeline.Position(de, start, end, instants) : null;
        double? activeStartPos = null, activeEndPos = null;
        if (schedule.IsAnyPeriodActive && !schedule.IsActivePeriodDhuha)
        {
            activeStartPos = schedule.ActivePeriodStart is { } asInstant
                ? (MochiDock.Core.PrayerTimeline.Position(asInstant, start, end, instants) ?? 0.0)
                : 0.0;
            activeEndPos = schedule.ActivePeriodEnd is { } aeInstant && aeInstant < end
                ? (MochiDock.Core.PrayerTimeline.Position(aeInstant, start, end, instants) ?? 1.0)
                : 1.0;
        }
        void Circle(Point point,double diameter,System.Windows.Media.Brush fill,System.Windows.Media.Brush? stroke=null)
        {
            var dot = new System.Windows.Shapes.Path
            {
                Data = new EllipseGeometry(point, diameter / 2.0, diameter / 2.0),
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = stroke != null ? 1.5 : 0,
                UseLayoutRounding = false,
                SnapsToDevicePixels = false
            };
            ArcCanvas.Children.Add(dot);
        }
        // Schematic prayer timeline: its peak is Dhuhr, not a measured solar altitude.
        ArcCanvas.Children.Add(new Line{X1=0,X2=width,Y1=38,Y2=38,Stroke=muted,Opacity=.25,StrokeDashArray=new DoubleCollection{3,3}});
        int count=Math.Max(2,(int)(width/6));
        for(int i=0;i<=count;i++)
        {
            double p=(double)i/count;Point point=ArcPoint(p,width);
            if((point-marker).Length<12||MochiDock.Core.PrayerTimeline.Slots.Any(slot=>Math.Abs(slot-p)*width<10))continue;
            bool inActiveFard = activeStartPos is { } aStart && activeEndPos is { } aEnd && p >= aStart && p <= aEnd;
            bool inDhuha = dhuhaStartPos is { } sPos && dhuhaEndPos is { } ePos && p >= sPos && p <= ePos;
            if (inActiveFard)
            {
                Circle(point, 2.8, accent);
                ArcCanvas.Children[ArcCanvas.Children.Count - 1].Opacity = 0.95;
            }
            else if (inDhuha)
            {
                Circle(point, schedule.IsDhuhaActive ? 2.8 : 2.4, sunGoldBrush);
                ArcCanvas.Children[ArcCanvas.Children.Count - 1].Opacity = schedule.IsDhuhaActive ? 0.95 : (p <= here ? 0.75 : 0.45);
            }
            else
            {
                Circle(point, 2.4, muted);
                ArcCanvas.Children[ArcCanvas.Children.Count - 1].Opacity = p <= here ? .8 : .25;
            }
        }
        for(int i=0;i<5;i++)
        {
            double slot=MochiDock.Core.PrayerTimeline.Slots[i];Point point=ArcPoint(slot,width);
            bool next=MochiDock.Core.PrayerTimeline.IsNextSlot(i,schedule.NextPrayerInstant,schedule.NowUtc,instants);
            bool ongoing = schedule.IsAnyPeriodActive && !schedule.IsActivePeriodDhuha &&
                string.Equals(prayers[i].Name, schedule.ActivePeriodName, StringComparison.OrdinalIgnoreCase);
            int size=MochiDock.Core.PrayerTimeline.TargetSize((point-marker).Length);

            if (ongoing)
            {
                // Active ongoing prayer dot: 100% concentric 6 DIP solid dot inside 12 DIP outer ring
                Circle(point, 12, Brushes.Transparent, accent);
                Circle(point, 6, accent);
            }
            else if (next)
            {
                // Upcoming prayer: target ring (size 19) or approaching accent dot
                if (size > 0)
                {
                    Circle(point, size, size == 19 ? Brushes.Transparent : accent, size == 19 ? accent : null);
                }
                else
                {
                    Circle(point, 5, accent);
                }
            }
            else
            {
                // Standard prayer dot: cleanly rendered 5 DIP dot that never vanishes
                Circle(point, 5, muted);
            }

            string displayTime=(i==0&&schedule.NextPrayer!=null&&string.Equals(schedule.NextPrayer.Name,"Fajr",StringComparison.OrdinalIgnoreCase)&&schedule.NowUtc>=instants[4])
                ? schedule.NextPrayer.FormattedTime
                : prayers[i].FormattedTime;
            var text=new TextBlock{Width=width/5,TextAlignment=TextAlignment.Center,Foreground=next?accent:(ongoing?ink:muted),FontWeight=(next||ongoing)?FontWeights.Bold:FontWeights.SemiBold};
            text.Inlines.Add(new System.Windows.Documents.Run(prayers[i].Name){FontSize=11});
            text.Inlines.Add(new System.Windows.Documents.LineBreak());
            text.Inlines.Add(new System.Windows.Documents.Run(displayTime){FontSize=12});
            Canvas.SetLeft(text,point.X-width/10);Canvas.SetTop(text,54);ArcCanvas.Children.Add(text);
        }
        // Sun vs Moon distinction: above horizon line (Y <= 38) vs below horizon line (Y > 38)
        bool isAboveHorizon = marker.Y <= 38.0;
        var sunHaloBrush = (System.Windows.Media.Brush)FindResource("IslandWarningSubtleBrush");
        var moonBrush = (System.Windows.Media.Brush)(TryFindResource("IslandHighlightBrush") ?? FindResource("IslandPurpleBrush"));
        var moonHaloBrush = (System.Windows.Media.Brush)FindResource("IslandHighlightSubtleBrush");

        bool showHalo = instants.Select((_,i)=>(ArcPoint(MochiDock.Core.PrayerTimeline.Slots[i],width)-marker).Length).Min()>=20.5;
        if(isAboveHorizon)
        {
            if(showHalo) Circle(marker, 18, sunHaloBrush);
            Circle(marker, 10, sunGoldBrush);
            // Subtle sun center core
            Circle(marker, 4, (System.Windows.Media.Brush)FindResource("IslandInkBrush"));
        }
        else
        {
            // Below horizon: render a recognizable crescent moon
            if(showHalo) Circle(marker, 18, moonHaloBrush);
            Circle(marker, 12, (System.Windows.Media.Brush)(TryFindResource("IslandGroundBrush") ?? Brushes.Black), moonBrush);
            var moonPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M8.88 6.25A3.6 3.6 0 1 1 4.54 1.9A3.15 3.15 0 0 0 8.88 6.25Z"),
                Fill = moonBrush,
                Width = 10,
                Height = 10,
                Stretch = Stretch.Uniform
            };
            Canvas.SetLeft(moonPath, marker.X - 5);
            Canvas.SetTop(moonPath, marker.Y - 5);
            ArcCanvas.Children.Add(moonPath);
        }
        string activeTip = string.IsNullOrEmpty(schedule.ActivePeriodStatusText) ? "" : $"\n{schedule.ActivePeriodStatusText}";
        string dhuhaExtra = !schedule.IsActivePeriodDhuha && !string.IsNullOrEmpty(schedule.DhuhaRangeText) ? $"\nDhuha: {schedule.DhuhaRangeText}" : "";
        ArcCanvas.ToolTip=$"Prayer timeline — {TimeZoneInfo.ConvertTime(schedule.NowUtc,zone):HH:mm:ss} {schedule.TimeZoneId}\nNext: {schedule.NextPrayer?.Name} {schedule.NextPrayer?.FormattedTime} {schedule.NextPrayerDayText}{activeTip}{dhuhaExtra}";
    }    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void ChangePlace_Click(object sender, RoutedEventArgs e)
    {
        App.OpenSettings(MochiDock.Core.SettingsSections.Location);
    }

    private void ReadQuran_Click(object sender, RoutedEventArgs e)
    {
        MochiDock.Services.ShellLauncher.OpenUri("https://quran.com");
    }

    private void RetryPrayer_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        if (sender is System.Windows.Controls.Button button)
            MochiDock.Services.UiAsync.Fire(() => MochiDock.Controls.RefreshFeedback.RunAsync(button, () => vm.UpdatePrayerScheduleAsync()), "PrayerCard");
        else
            MochiDock.Services.UiAsync.Fire(() => vm.UpdatePrayerScheduleAsync(), "PrayerCard");
    }

    private void SoundAdzan_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.PrayerSoundMode = "Adzan";
            UpdateSoundButtonVisuals();
        }
    }

    private void StopAudio_Click(object sender, RoutedEventArgs e)
    {
        MochiDock.Services.PrayerAudio.Stop();
        UpdateSoundButtonVisuals();
    }

    private void SoundTone_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.PrayerSoundMode = "Tone";
            UpdateSoundButtonVisuals();
            ViewModel.PreviewPrayerSound(); // choosing Tone plays the chime once, so the choice is audible right away
        }
    }

    private void SoundSilent_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.PrayerSoundMode = "Silent";
            UpdateSoundButtonVisuals();
            MochiDock.Services.PrayerAudio.Stop();
        }
    }

    private void UpdateSoundButtonVisuals()
    {
        string mode = ViewModel?.PrayerSoundMode ?? "Tone";
        HighlightSoundButton(mode switch
        {
            "Adzan" => SoundAdzanBtn,
            "Silent" => SoundSilentBtn,
            _ => SoundToneBtn
        });
        StopAudioBtn.Visibility = MochiDock.Services.PrayerAudio.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HighlightSoundButton(System.Windows.Controls.Button activeBtn)
    {
        // The chosen one is filled with the accent (the same fill as primary buttons); the other is flat and muted. The earlier chip-active
        // fill was almost the colour of the pill itself, so the choice could not be seen.
        foreach (var button in new[] { SoundAdzanBtn, SoundToneBtn, SoundSilentBtn })
        {
            bool active = ReferenceEquals(button, activeBtn);
            button.Tag = active ? "Selected" : null;
            System.Windows.Automation.AutomationProperties.SetHelpText(button, active ? "Selected" : "");
        }
    }

    /// <summary>Height the Fasting tab needs to show its list without scrolling; 0 on the other tabs, which use the card's own height.</summary>
    public double PreferredHeight { get; private set; }
    /// <summary>Raised when <see cref="PreferredHeight"/> changed, so the dock can fit the card.</summary>
    public event Action? PreferredHeightChanged;

    public const double MinDockHeight = 270, MaxDockHeight = 410;

    /// <summary>The open dock's height for this card; <paramref name="chrome"/> is what the dock uses around it (header row, padding).</summary>
    public static double DockHeight(double chrome, double preferred) =>
        preferred <= 0 ? MinDockHeight : chrome <= 0 ? MaxDockHeight : Math.Clamp(Math.Ceiling(chrome + preferred), MinDockHeight, MaxDockHeight);

    private void FastingContent_SizeChanged(object sender, SizeChangedEventArgs e) => FitFasting();

    // Only grows while the tab is open: ticking a fast near the bottom must not pull the dock away from under the mouse, which closes it.
    private void FitFasting()
    {
        if (FastingPanel.Visibility != Visibility.Visible || FastingContent.ActualHeight <= 0) return;
        double height = CardRoot.RowDefinitions[0].ActualHeight + FastingPanel.RowDefinitions[0].ActualHeight + FastingContent.ActualHeight + FastingPanel.RowDefinitions[2].ActualHeight;
        if (height < PreferredHeight + 1) return;
        PreferredHeight = height;
        PreferredHeightChanged?.Invoke();
    }

    private void ShowTab(System.Windows.Controls.Button chosen)
    {
        bool fasting = ReferenceEquals(chosen, FastingTabBtn), wasFitted = PreferredHeight > 0;
        CardRoot.VerticalAlignment = fasting ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        PreferredHeight = 0;
        if (fasting) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FitFasting);   // once the list is laid out
        else if (wasFitted) PreferredHeightChanged?.Invoke();
        foreach (var (button, panel) in new (System.Windows.Controls.Button, FrameworkElement)[] { (ScheduleTabBtn, SchedulePanel), (FastingTabBtn, FastingPanel), (LogTabBtn, LogPanel) })
        {
            bool on = ReferenceEquals(button, chosen);
            button.Tag = on ? "Selected" : null;
            panel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ScheduleTab_Click(object sender, RoutedEventArgs e) => ShowTab(ScheduleTabBtn);

    private void FastingTab_Click(object sender, RoutedEventArgs e)
    {
        ShowTab(FastingTabBtn);
        RefreshFastingUi();
    }

    private string? _autoPlanFeedback;

    private void RefreshFastingUi()
    {
        if (ViewModel == null) return;
        var summary = ViewModel.GetQadhaSummary();
        QadhaSummaryText.Text = summary.Remaining == 0
            ? $"0 qadha left · {summary.DaysToRamadan} days to Ramadan"
            : $"{summary.Remaining} left · {summary.DaysToRamadan} days to Ramadan · ~{summary.PerWeekNeeded}/week";
        if (!QadhaInputBox.IsKeyboardFocused)
            QadhaInputBox.Text = ViewModel.Fasting.Data.OpeningQadhaBalance.ToString(CultureInfo.InvariantCulture);

        int offset = ViewModel.Fasting.Data.RamadanStartOffsetDays;
        RamadanOffsetText.Text = offset == 0
            ? "Ramadan start: Umm al-Qura"
            : $"Ramadan start: Umm al-Qura {(offset > 0 ? "+" : "")}{offset}d";

        var yesterday = DateTime.Today.AddDays(-1);
        bool yesterdayRamadan = MochiDock.Core.FastingPolicy.IsRamadan(yesterday, offset)
            && ViewModel.GetRamadanStatus(yesterday) == null;
        bool yesterdayQadha = !MochiDock.Core.FastingPolicy.IsRamadan(yesterday, offset)
            && ViewModel.GetQadhaStatus(yesterday) == MochiDock.Core.FastingPolicy.StatusPlanned;
        YesterdayCheckRow.Visibility = (yesterdayRamadan || yesterdayQadha)
            ? Visibility.Visible : Visibility.Collapsed;

        RefreshRamadanSection(offset);
        RefreshFastingList();
    }

    private void RefreshRamadanSection(int offset)
    {
        if (ViewModel == null) return;
        var (hijriYear, days, isFolded) = MochiDock.Core.FastingPolicy.GetRamadanWindow(DateTime.Today, offset);
        if (days.Count == 0)
        {
            RamadanSection.Visibility = Visibility.Collapsed;
            LastRamadanExpander.Visibility = Visibility.Collapsed;
            return;
        }

        int fasted = 0, missed = 0, unlogged = 0;
        var positiveBrush = (System.Windows.Media.Brush)FindResource("IslandPositiveBrush");
        var negativeBrush = (System.Windows.Media.Brush)FindResource("IslandNegativeBrush");
        var defaultBg = (System.Windows.Media.Brush)FindResource("IslandSubCardBackgroundBrush");
        var defaultBorder = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush");

        var chips = days.Select((d, idx) =>
        {
            var st = ViewModel.GetRamadanStatus(d);
            if (st == MochiDock.Core.FastingPolicy.StatusFasted) fasted++;
            else if (st == MochiDock.Core.FastingPolicy.StatusMissed) missed++;
            else unlogged++;

            return new
            {
                Day = (idx + 1).ToString(CultureInfo.InvariantCulture),
                Date = d,
                Tip = $"{MochiDock.Core.DateDisplay.Short(d)} · {st ?? "Not logged"} (click to cycle)",
                ChipBackground = st == MochiDock.Core.FastingPolicy.StatusFasted ? positiveBrush
                    : st == MochiDock.Core.FastingPolicy.StatusMissed ? negativeBrush : defaultBg,
                ChipBorder = st == MochiDock.Core.FastingPolicy.StatusFasted ? positiveBrush
                    : st == MochiDock.Core.FastingPolicy.StatusMissed ? negativeBrush : defaultBorder,
            };
        }).ToList();

        if (!isFolded)
        {
            RamadanSectionTitle.Text = $"RAMADAN {hijriYear}";
            RamadanSummaryText.Text = $"{fasted} fasted · {missed} missed · {unlogged} not logged";
            RamadanChipsList.ItemsSource = chips;
            RamadanSection.Visibility = Visibility.Visible;
            LastRamadanExpander.Visibility = Visibility.Collapsed;
        }
        else
        {
            RamadanSection.Visibility = Visibility.Collapsed;
            LastRamadanExpander.Header = $"Last Ramadan ({missed} missed)";
            LastRamadanChipsList.ItemsSource = chips;
            LastRamadanExpander.Visibility = Visibility.Visible;
        }
    }

    private sealed record FastRow(DateTime Date, string Header, string Tags, bool Planned, bool Done, string? Tip)
    {
        public Visibility PlanVisibility => Planned || Done ? Visibility.Collapsed : Visibility.Visible;
        public Visibility CheckVisibility => Planned || Done ? Visibility.Visible : Visibility.Collapsed;
        public bool CheckEnabled => Date <= DateTime.Today;
    }

    private void RefreshFastingList()
    {
        if (ViewModel == null) return;
        var today = DateTime.Today;
        var data = ViewModel.Fasting.Data;
        var logged = data.QadhaDays
            .Select(kv => (Ok: DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d), Date: d, Status: kv.Value))
            .Where(x => x.Ok)
            .OrderBy(x => x.Date)
            .ToList();

        string Header(DateTime date)
        {
            var length = ViewModel.GetFastDurationForDate(date);
            return MochiDock.Core.DateDisplay.Short(date)
                + (length > TimeSpan.Zero ? $" · {(int)length.TotalHours}h {length.Minutes:00}m" : "");
        }

        FastRow Row(DateTime date, string status)
        {
            var (primaryJp, primaryId) = MochiDock.Core.HolidayEngine.PrimaryHolidayFlags(
                ViewModel.ShowJapanHolidays,
                ViewModel.ShowIndonesiaHolidays,
                ViewModel.PrimaryHolidayCountry);
            return new(date, Header(date),
                MochiDock.Core.FastingPolicy.BuildDayTags(date,
                    MochiDock.Core.FastingPolicy.IsDayOff(date, primaryJp, primaryId, ViewModel.CountJointLeaveAsDayOff),
                    MochiDock.Core.FastingPolicy.IsAyyamulBidh(date, data.RamadanStartOffsetDays)),
                status == MochiDock.Core.FastingPolicy.StatusPlanned, status == MochiDock.Core.FastingPolicy.StatusDone,
                ViewModel.IsFastPlannedByHand(date) ? "Planned by you" : null);
        }

        var planned = logged.Where(x => x.Status == MochiDock.Core.FastingPolicy.StatusPlanned).Select(x => Row(x.Date, x.Status)).ToList();
        var done = logged.Where(x => x.Status == MochiDock.Core.FastingPolicy.StatusDone).ToList();

        // With nothing planned yet, offer the best days instead of an empty list.
        bool suggesting = planned.Count == 0 && ViewModel.GetQadhaSummary().Remaining > 0;
        if (suggesting)
            planned = ViewModel.GetFastingSuggestions().Select(s => Row(s.Date, s.Status)).ToList();
        FastingListTitle.Text = !ViewModel.HasFastingLocation ? "SET YOUR PRAYER LOCATION FOR DAY LENGTHS"
            : suggesting ? "GOOD DAYS" : $"PLANNED ({planned.Count})";
        FastingSuggestionsList.ItemsSource = planned;

        DoneFastsExpander.Header = $"Done ({done.Count})";
        DoneFastsExpander.Visibility = done.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DoneFastsList.ItemsSource = done.Select(x => Row(x.Date, x.Status)).ToList();

        FastingFeedbackText.Text = _autoPlanFeedback ?? $"{done.Count} done · {logged.Count - done.Count} planned";
    }

    private void FastingRow_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ViewModel != null && sender is FrameworkElement { Tag: DateTime date } row)
            e.Handled = FastingMenu.Open(row, ViewModel, date);
    }

    private void OnFastingChanged()
    {
        _autoPlanFeedback = null;
        bool enabled = ViewModel?.EnableFastingTracker == true, log = ViewModel?.EnablePrayerLog == true;
        FastingSwitch.Visibility = enabled || log ? Visibility.Visible : Visibility.Collapsed;
        FastingTabBtn.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        LogTabBtn.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
        if (!log && LogPanel.Visibility == Visibility.Visible) ScheduleTab_Click(this, new RoutedEventArgs());
        if (LogPanel.Visibility == Visibility.Visible) RefreshLog();
        if (!enabled && FastingPanel.Visibility == Visibility.Visible) ScheduleTab_Click(this, new RoutedEventArgs());
        if (FastingPanel.Visibility == Visibility.Visible) RefreshFastingUi();
    }

    private void QadhaMinus_Click(object sender, RoutedEventArgs e) { ViewModel?.AdjustQadhaOpening(-1); RefreshFastingUi(); }
    private void QadhaPlus_Click(object sender, RoutedEventArgs e) { ViewModel?.AdjustQadhaOpening(1); RefreshFastingUi(); }

    private void QadhaInput_LostFocus(object sender, RoutedEventArgs e) => CommitQadhaInput();
    private void QadhaInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitQadhaInput();
        e.Handled = true;
    }

    private void CommitQadhaInput()
    {
        if (ViewModel == null) return;
        if (int.TryParse((QadhaInputBox.Text ?? "").Trim(), out int count))
            ViewModel.SetQadhaOpening(count);
        RefreshFastingUi();
    }

    private void AutoPlan_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || !FastingMenu.ConfirmRebuild(ViewModel, this)) return;
        ViewModel.AutoPlanQadha();
        var todayKey = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var plannedDates = ViewModel.Fasting.Data.QadhaDays
            .Where(kv => string.Equals(kv.Value, MochiDock.Core.FastingPolicy.StatusPlanned, StringComparison.OrdinalIgnoreCase) && string.CompareOrdinal(kv.Key, todayKey) >= 0)
            .Select(kv => DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null)
            .Where(d => d.HasValue)
            .Select(d => d!.Value)
            .OrderBy(d => d)
            .ToList();
        _autoPlanFeedback = plannedDates.Count > 0
            ? $"{plannedDates.Count} planned · next {MochiDock.Core.DateDisplay.Short(plannedDates[0])}"
            : "0 planned";
        RefreshFastingUi();
    }

    private void SeeCalendar_Click(object sender, RoutedEventArgs e) => ViewModel?.ShowToday();

    private void YesterdayYes_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var yesterday = DateTime.Today.AddDays(-1);
        int offset = ViewModel.Fasting.Data.RamadanStartOffsetDays;
        if (MochiDock.Core.FastingPolicy.IsRamadan(yesterday, offset))
            ViewModel.MarkRamadanDay(yesterday, MochiDock.Core.FastingPolicy.StatusFasted);
        else
            ViewModel.MarkFastingDay(yesterday, MochiDock.Core.FastingPolicy.StatusDone);
        RefreshFastingUi();
    }

    private void YesterdayNo_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var yesterday = DateTime.Today.AddDays(-1);
        int offset = ViewModel.Fasting.Data.RamadanStartOffsetDays;
        if (MochiDock.Core.FastingPolicy.IsRamadan(yesterday, offset))
        {
            if (ViewModel.MarkRamadanDay(yesterday, MochiDock.Core.FastingPolicy.StatusMissed))
                MochiDialog.Confirm(new DialogSpec("Missed Ramadan day",
                    "Missed days are added to what you owe. Lower your count if you already included them.",
                    ConfirmText: "OK", CancelText: ""), Window.GetWindow(this));
        }
        else
        {
            ViewModel.MarkFastingDay(yesterday, null);
            _autoPlanFeedback = "1 fast not planned yet · Auto-plan";
        }
        RefreshFastingUi();
    }

    private void RamadanChip_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not System.Windows.Controls.Button { Tag: DateTime date }) return;
        if (ViewModel.ToggleRamadanDay(date))
            MochiDialog.Confirm(new DialogSpec("Missed Ramadan day",
                "Missed days are added to what you owe. Lower your count if you already included them.",
                ConfirmText: "OK", CancelText: ""), Window.GetWindow(this));
        RefreshFastingUi();
    }

    private void FastCheck_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null && sender is System.Windows.Controls.CheckBox { Tag: DateTime date } box)
            ViewModel.SetFasted(date, box.IsChecked == true);
    }

    private void ToggleQadhaDay_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not System.Windows.Controls.Button { Tag: DateTime date }) return;
        ViewModel.ToggleQadhaDay(date);
        RefreshFastingUi();
    }
}
