using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using FocusGuard.Core.Scheduling;
using FocusGuard.UI.Services;
using FocusGuard.UI.Theme;

namespace FocusGuard.UI.Controls;

/// <summary>
/// A week of half-hour slots. Click or drag to paint blocked time; dragging from a painted slot erases instead.
/// Keyboard: arrows move, Space toggles, Shift+arrows paint as you move.
/// Edits the bound <see cref="WeekSlotGrid"/> in place and raises <see cref="SlotsChanged"/>.
/// The element itself stays LeftToRight (so WPF never mirrors its drawn text); when <see cref="IsMirrored"/> is
/// set (Arabic UI) it lays the timeline out right-to-left itself: day names on the right, 00:00 at the right edge,
/// and Left/Right arrows follow what you see. Arabic weeks start on Sunday, English weeks on Monday.
/// </summary>
public sealed class WeekScheduleGrid : FrameworkElement
{
    private static readonly DayOfWeek[] MondayFirst =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
    private static readonly DayOfWeek[] SundayFirst =
        [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday];

    private const double MinLabelWidth = 44;
    private const double HeaderHeight = 22;
    private const double RowHeight = 34;
    private const double RowGap = 4;

    private bool? _paintValue;
    private (int Row, int Slot) _cursor = (0, 18);
    private double _labelWidth = MinLabelWidth;

    private static DayOfWeek[] RowDays => LocalizationService.Instance.IsArabic ? SundayFirst : MondayFirst;

    public static readonly DependencyProperty GridProperty = DependencyProperty.Register(
        nameof(Grid), typeof(WeekSlotGrid), typeof(WeekScheduleGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(WeekScheduleGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMirroredProperty = DependencyProperty.Register(
        nameof(IsMirrored), typeof(bool), typeof(WeekScheduleGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly RoutedEvent SlotsChangedEvent = EventManager.RegisterRoutedEvent(
        nameof(SlotsChanged), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(WeekScheduleGrid));

    public WeekScheduleGrid()
    {
        Focusable = true;
        FocusVisualStyle = null; // the cursor cell is the focus indicator
        FlowDirection = FlowDirection.LeftToRight;
        AutomationProperties.SetName(this, L.T("Sched.WeekA11y"));
        SaudiTheme.Applied += (_, _) => InvalidateVisual();
        LocalizationService.Instance.LanguageChanged += (_, _) =>
        {
            AutomationProperties.SetName(this, L.T("Sched.WeekA11y"));
            InvalidateVisual();
        };
        Height = HeaderHeight + RowDays.Length * (RowHeight + RowGap);
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
        Wpf.Ui.Appearance.ApplicationThemeManager.Changed += (_, _) => Dispatcher.BeginInvoke(InvalidateVisual);
    }

    public WeekSlotGrid? Grid
    {
        get => (WeekSlotGrid?)GetValue(GridProperty);
        set => SetValue(GridProperty, value);
    }

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>Lay the week out right-to-left (bind to the UI direction).</summary>
    public bool IsMirrored
    {
        get => (bool)GetValue(IsMirroredProperty);
        set => SetValue(IsMirroredProperty, value);
    }

    public event RoutedEventHandler SlotsChanged
    {
        add => AddHandler(SlotsChangedEvent, value);
        remove => RemoveHandler(SlotsChangedEvent, value);
    }

    private double TrackLeft => IsMirrored ? 0 : _labelWidth;
    private double TrackWidth => Math.Max(0, ActualWidth - _labelWidth);
    private double SlotWidth => Math.Max(4, TrackWidth / WeekSlotGrid.SlotsPerDay);

    /// <summary>X of a time position (in slots from midnight), honouring the mirrored layout.</summary>
    private double X(double slots) => IsMirrored ? TrackLeft + TrackWidth - slots * SlotWidth : TrackLeft + slots * SlotWidth;

    private Rect SlotRun(int row, int start, int end)
    {
        var a = X(start);
        var b = X(end);
        return new Rect(Math.Min(a, b), HeaderHeight + row * (RowHeight + RowGap), Math.Abs(b - a), RowHeight);
    }

    private Rect CellRect(int row, int slot) => SlotRun(row, slot, slot + 1);

    protected override void OnRender(DrawingContext dc)
    {
        var grid = Grid;
        var fill = Brush("BrandPrimaryBrush", Brushes.SeaGreen);
        var empty = Brush("ScheduleGridEmptyBrush", Brushes.WhiteSmoke);
        var line = Brush("ScheduleGridLineBrush", Brushes.LightGray);
        var text = Brush("TextFillColorSecondaryBrush", Brushes.Gray);
        var focus = Brush("FocusRingBrush", Brushes.Black);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var font = TryFindResource("AppArabicFont") as FontFamily ?? new FontFamily("Segoe UI");
        var typeface = new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var culture = LocalizationService.Instance.Culture;
        var days = RowDays;

        // Day names are measured so longer Arabic names ("الأربعاء") never collide with the track.
        var dayLabels = days.Select(d => new FormattedText(culture.DateTimeFormat.GetAbbreviatedDayName(d),
            culture, FlowDirection.LeftToRight, typeface, 13, text, dpi)).ToArray();
        _labelWidth = Math.Max(MinLabelWidth, Math.Ceiling(dayLabels.Max(l => l.WidthIncludingTrailingWhitespace)) + 12);
        var linePen = new Pen(line, 1);
        linePen.Freeze();

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit-testable everywhere

        // Hour labels every three hours, with a faint tick down the rows.
        for (var hour = 0; hour <= 24; hour += 3)
        {
            var x = X(hour * 2);
            var label = new FormattedText(hour.ToString("00", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, text, dpi);
            dc.DrawText(label, new Point(Math.Clamp(x - label.Width / 2, 0, Math.Max(0, ActualWidth - label.Width)), 2));
        }

        for (var row = 0; row < days.Length; row++)
        {
            var day = days[row];
            var y = HeaderHeight + row * (RowHeight + RowGap);
            var dayLabel = dayLabels[row];
            var labelX = IsMirrored ? ActualWidth - dayLabel.Width : 0;
            dc.DrawText(dayLabel, new Point(labelX, y + (RowHeight - dayLabel.Height) / 2));

            dc.DrawRoundedRectangle(empty, null, new Rect(TrackLeft, y, TrackWidth, RowHeight), 4, 4);

            if (grid is not null)
            {
                // Draw painted runs as single bars so a block reads as one piece of time.
                var s = 0;
                while (s < WeekSlotGrid.SlotsPerDay)
                {
                    if (!grid[day, s]) { s++; continue; }
                    var start = s;
                    while (s < WeekSlotGrid.SlotsPerDay && grid[day, s]) s++;
                    var r = SlotRun(row, start, s);
                    dc.PushOpacity(IsReadOnly ? 0.55 : 1);
                    dc.DrawRoundedRectangle(fill, null, r, 4, 4);
                    dc.Pop();
                }
            }

            for (var hour = 3; hour < 24; hour += 3)
            {
                var x = X(hour * 2);
                dc.DrawLine(linePen, new Point(x, y + 4), new Point(x, y + RowHeight - 4));
            }
        }

        if (IsKeyboardFocused)
        {
            var pen = new Pen(focus, 2);
            dc.DrawRectangle(null, pen, CellRect(_cursor.Row, _cursor.Slot));
        }
    }

    private Brush Brush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    private (int Row, int Slot)? HitTest(Point p)
    {
        if (p.Y < HeaderHeight || p.X < TrackLeft || p.X >= TrackLeft + TrackWidth) return null;
        var row = (int)((p.Y - HeaderHeight) / (RowHeight + RowGap));
        var offset = IsMirrored ? TrackLeft + TrackWidth - p.X : p.X - TrackLeft;
        var slot = (int)(offset / SlotWidth);
        if (row < 0 || row >= RowDays.Length || slot < 0 || slot >= WeekSlotGrid.SlotsPerDay) return null;
        return (row, slot);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (IsReadOnly || Grid is null || HitTest(e.GetPosition(this)) is not { } cell) return;

        _paintValue = !Grid[RowDays[cell.Row], cell.Slot];
        _cursor = cell;
        CaptureMouse();
        Paint(cell);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_paintValue is null || HitTest(e.GetPosition(this)) is not { } cell) return;
        _cursor = cell;
        Paint(cell);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_paintValue is null) return;
        _paintValue = null;
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _paintValue = null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var (row, slot) = _cursor;
        var earlier = IsMirrored ? Key.Right : Key.Left; // arrows follow the visual direction
        var later = IsMirrored ? Key.Left : Key.Right;
        switch (e.Key)
        {
            case var k when k == earlier: slot = Math.Max(0, slot - 1); break;
            case var k when k == later: slot = Math.Min(WeekSlotGrid.SlotsPerDay - 1, slot + 1); break;
            case Key.Up: row = Math.Max(0, row - 1); break;
            case Key.Down: row = Math.Min(RowDays.Length - 1, row + 1); break;
            case Key.Space when !IsReadOnly && Grid is not null:
                Grid[RowDays[row], slot] = !Grid[RowDays[row], slot];
                RaiseEvent(new RoutedEventArgs(SlotsChangedEvent, this));
                InvalidateVisual();
                e.Handled = true;
                return;
            default: return;
        }

        _cursor = (row, slot);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !IsReadOnly && Grid is not null)
        {
            _paintValue = true;
            Paint(_cursor);
            _paintValue = null;
        }
        InvalidateVisual();
        e.Handled = true;
    }

    private void Paint((int Row, int Slot) cell)
    {
        if (Grid is null || _paintValue is not { } value) return;
        var day = RowDays[cell.Row];
        if (Grid[day, cell.Slot] == value) { InvalidateVisual(); return; }

        Grid[day, cell.Slot] = value;
        InvalidateVisual();
        RaiseEvent(new RoutedEventArgs(SlotsChangedEvent, this));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new WeekScheduleGridAutomationPeer(this);

    private sealed class WeekScheduleGridAutomationPeer(WeekScheduleGrid owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetClassNameCore() => nameof(WeekScheduleGrid);
        protected override bool IsControlElementCore() => true;
        protected override bool IsKeyboardFocusableCore() => true;
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, Height);
}
