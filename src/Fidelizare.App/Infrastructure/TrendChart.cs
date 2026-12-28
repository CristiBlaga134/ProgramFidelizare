using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Fidelizare.App.Infrastructure;

public enum ChartForm
{
    /// <summary>O singură măsură, câte o coloană pe zi.</summary>
    Columns,

    /// <summary>Două măsuri cu aceeași unitate, de comparat între ele.</summary>
    Lines,
}

/// <param name="Brush">Null pentru culoarea programului, aleasă de magazin.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<double> Values, Brush? Brush = null);

/// <summary>Tot ce îi trebuie graficului ca să se deseneze.</summary>
public sealed class ChartData
{
    public required ChartForm Form { get; init; }

    /// <summary>Etichetele scurte de sub axă.</summary>
    public required IReadOnlyList<string> Labels { get; init; }

    /// <summary>Denumirea completă, din caseta care apare la trecerea cu mouse-ul.</summary>
    public required IReadOnlyList<string> FullLabels { get; init; }

    public required IReadOnlyList<ChartSeries> Series { get; init; }

    /// <summary>Cum se scrie o valoare în casetă, cu unitatea ei.</summary>
    public required Func<double, string> Format { get; init; }

    public string EmptyText { get; init; } = "Nimic de arătat în perioada aleasă.";
}

/// <summary>
/// Grafic simplu, desenat direct: coloane sau linii, o singură axă, valori la
/// trecerea cu mouse-ul sau cu săgețile de pe tastatură.
///
/// Este scris aici, nu luat dintr-o bibliotecă: programul are nevoie de două forme de
/// grafic, iar o bibliotecă ar mări installerul și ar trebui ținută la zi.
/// </summary>
public sealed class TrendChart : FrameworkElement
{
    private const double MaxColumnWidth = 24;
    private const double AxisHeight = 24;
    private const double TopSpace = 22;
    private const double LabelGap = 10;

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(TrendChart),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    private ChartData? _data;
    private int _hovered = -1;

    public TrendChart()
    {
        Focusable = true;
        SnapsToDevicePixels = true;
        ClipToBounds = true;

        // Magazinul își alege culoarea programului, iar graficul o urmează pe loc.
        SetResourceReference(AccentProperty, "Accent");
    }

    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public ChartData? Data
    {
        get => _data;
        set
        {
            _data = value;
            _hovered = -1;
            InvalidateVisual();
        }
    }

    /// <summary>Poziția evidențiată, sau -1.</summary>
    public int Hovered
    {
        get => _hovered;
        set
        {
            var clamped = _data is null ? -1 : Math.Clamp(value, -1, _data.Labels.Count - 1);
            if (clamped == _hovered)
                return;

            _hovered = clamped;
            InvalidateVisual();
        }
    }

    // --------------------------------------------------------------- Interacțiune

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        // Se caută cea mai apropiată zi, nu coloana de sub cursor: o coloană subțire
        // sau o zi cu zero n-ar putea fi nimerite.
        if (_data is null || !HasValues(_data))
            return;

        var plot = GetPlot(_data, GetScale(_data));
        var position = e.GetPosition(this).X - plot.Left;
        Hovered = position < 0 || position > plot.Width
            ? -1
            : (int)(position / (plot.Width / _data.Labels.Count));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hovered = -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (_data is null || e.Key is not (Key.Left or Key.Right))
            return;

        Hovered = _hovered < 0
            ? _data.Labels.Count - 1
            : Math.Max(0, _hovered + (e.Key == Key.Left ? -1 : 1));
        e.Handled = true;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Hovered = -1;
    }

    // -------------------------------------------------------------------- Desen

    protected override void OnRender(DrawingContext dc)
    {
        // Fundalul transparent face ca mouse-ul să fie simțit și între coloane.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        if (_data is null || ActualWidth < 80 || ActualHeight < 80)
            return;

        if (!HasValues(_data))
        {
            var empty = Text(_data.EmptyText, 13, Token("TextMuted"));
            dc.DrawText(empty, new Point((ActualWidth - empty.Width) / 2, (ActualHeight - empty.Height) / 2));
            return;
        }

        var scale = GetScale(_data);
        var plot = GetPlot(_data, scale);

        DrawAxes(dc, _data, scale, plot);

        if (_data.Form == ChartForm.Columns)
            DrawColumns(dc, _data, scale, plot);
        else
            DrawLines(dc, _data, scale, plot);

        if (_hovered >= 0)
            DrawTooltip(dc, _data, plot);
    }

    private void DrawAxes(DrawingContext dc, ChartData data, Scale scale, Rect plot)
    {
        var grid = Hairline("Border");
        var muted = Token("TextMuted");

        for (var value = 0d; value <= scale.Max + scale.Step / 2; value += scale.Step)
        {
            var y = Snap(plot.Bottom - value / scale.Max * plot.Height);
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));

            var label = Text(scale.Label(value), 11, muted);
            dc.DrawText(label, new Point(plot.Left - LabelGap - label.Width, y - label.Height / 2));
        }

        // Etichetele se răresc până încap, pornind de la ultima: „astăzi” se vede mereu.
        var band = plot.Width / data.Labels.Count;
        var widest = data.Labels.Max(l => Text(l, 11, muted).Width);
        var stride = Math.Max(1, (int)Math.Ceiling((widest + 14) / band));

        for (var i = data.Labels.Count - 1; i >= 0; i -= stride)
        {
            var label = Text(data.Labels[i], 11, muted);
            var x = Math.Clamp(plot.Left + band * (i + 0.5) - label.Width / 2, 0, ActualWidth - label.Width);
            dc.DrawText(label, new Point(x, plot.Bottom + 7));
        }
    }

    private void DrawColumns(DrawingContext dc, ChartData data, Scale scale, Rect plot)
    {
        var series = data.Series[0];
        var brush = series.Brush ?? Accent;
        var band = plot.Width / data.Labels.Count;
        var width = Math.Max(2, Math.Min(MaxColumnWidth, band - Math.Max(2, band * 0.3)));
        var peak = IndexOfMax(series.Values);

        for (var i = 0; i < series.Values.Count; i++)
        {
            var center = plot.Left + band * (i + 0.5);

            if (i == _hovered)
                dc.DrawRectangle(Token("Bg"), null, new Rect(plot.Left + band * i, plot.Top, band, plot.Height));

            var height = series.Values[i] / scale.Max * plot.Height;
            if (height <= 0)
                continue;

            var column = new Rect(center - width / 2, plot.Bottom - height, width, height);
            dc.DrawGeometry(brush, null, RoundedTop(column, Math.Min(4, Math.Min(width / 2, height))));

            // Câte un număr pe fiecare coloană ar fi de necitit la 30 de zile: atunci se
            // scrie doar vârful, iar restul se văd la trecerea cu mouse-ul și în tabel.
            var label = Text(scale.Label(Math.Round(series.Values[i], series.Values[i] < 10 ? 1 : 0)), 11, Token("Text"), true);
            if (i == peak || (series.Values.Count <= 7 && label.Width < band - 4))
            {
                var x = Math.Clamp(center - label.Width / 2, plot.Left, Math.Max(plot.Left, plot.Right - label.Width));
                dc.DrawText(label, new Point(x, column.Top - label.Height - 3));
            }
        }
    }

    private void DrawLines(DrawingContext dc, ChartData data, Scale scale, Rect plot)
    {
        var band = plot.Width / data.Labels.Count;
        Point At(ChartSeries series, int i) => new(
            plot.Left + band * (i + 0.5),
            plot.Bottom - series.Values[i] / scale.Max * plot.Height);

        if (_hovered >= 0)
        {
            var x = Snap(plot.Left + band * (_hovered + 0.5));
            dc.DrawLine(Hairline("BorderStrong"), new Point(x, plot.Top), new Point(x, plot.Bottom));
        }

        foreach (var series in data.Series)
        {
            var pen = new Pen(series.Brush ?? Accent, 2)
            {
                LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
            };

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(At(series, 0), isFilled: false, isClosed: false);
                for (var i = 1; i < series.Values.Count; i++)
                    context.LineTo(At(series, i), isStroked: true, isSmoothJoin: true);
            }

            dc.DrawGeometry(null, pen, geometry);
        }

        // Punctele se pun peste toate liniile, cu un inel alb, ca să se vadă și unde
        // liniile se încrucișează.
        var marked = _hovered >= 0 ? _hovered : data.Labels.Count - 1;
        foreach (var series in data.Series)
            dc.DrawEllipse(series.Brush ?? Accent, new Pen(Token("Surface"), 2), At(series, marked), 5, 5);
    }

    private void DrawTooltip(DrawingContext dc, ChartData data, Rect plot)
    {
        const double padding = 12;
        const double keyWidth = 20;

        var title = Text(data.FullLabels[_hovered], 11, Token("TextMuted"));
        var rows = data.Series.Select(s => (
            Value: Text(data.Format(s.Values[_hovered]), 13, Token("Text"), true),
            Name: Text(s.Name, 12, Token("TextMuted")),
            Brush: s.Brush ?? Accent)).ToList();

        // La o singură măsură, titlul graficului spune deja ce este.
        var keyed = rows.Count > 1;
        var width = padding * 2 + Math.Max(title.Width,
            rows.Max(r => keyed ? keyWidth + r.Value.Width + 8 + r.Name.Width : r.Value.Width));
        var height = padding * 2 + title.Height + rows.Sum(r => r.Value.Height + 4);

        var band = plot.Width / data.Labels.Count;
        var center = plot.Left + band * (_hovered + 0.5);
        var left = center + 14 + width <= ActualWidth ? center + 14 : center - 14 - width;
        var box = new Rect(Snap(Math.Max(0, left)), Snap(plot.Top + 4), Math.Ceiling(width), Math.Ceiling(height));

        dc.DrawRoundedRectangle(Token("Surface"), Hairline("BorderStrong"), box, 6, 6);
        dc.DrawText(title, new Point(box.Left + padding, box.Top + padding));

        var y = box.Top + padding + title.Height + 4;
        foreach (var row in rows)
        {
            var x = box.Left + padding;

            if (keyed)
            {
                var middle = y + row.Value.Height / 2;
                dc.DrawLine(new Pen(row.Brush, 2), new Point(x, middle), new Point(x + 13, middle));
                x += keyWidth;
            }

            dc.DrawText(row.Value, new Point(x, y));

            if (keyed)
                dc.DrawText(row.Name, new Point(x + row.Value.Width + 8, y + (row.Value.Height - row.Name.Height) / 2));

            y += row.Value.Height + 4;
        }
    }

    // ------------------------------------------------------------------- Calcule

    private readonly record struct Scale(double Max, double Step)
    {
        /// <summary>Întreg până la 10.000; de acolo „12,5 mii”, ca axa să rămână îngustă.</summary>
        public string Label(double value) => Max >= 10_000 && value >= 1000
            ? $"{value / 1000:0.#} mii"
            : value.ToString(value == Math.Floor(value) ? "N0" : "N1", CultureInfo.CurrentCulture);
    }

    private static bool HasValues(ChartData data) => data.Labels.Count > 0 && data.Series.Any(s => s.Values.Any(v => v > 0));

    /// <summary>Trepte rotunde: 1, 2 sau 5 urmat de zerouri, niciodată sub 1.</summary>
    private static Scale GetScale(ChartData data)
    {
        var max = Math.Max(1, data.Series.Max(s => s.Values.Max()));
        var rough = max / 4;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = new[] { 1, 2, 5, 10 }.Select(m => m * magnitude).First(s => s >= rough * 0.999);

        step = Math.Max(1, step);
        return new Scale(Math.Ceiling(max / step - 0.001) * step, step);
    }

    private Rect GetPlot(ChartData data, Scale scale)
    {
        var axis = 0d;
        for (var value = 0d; value <= scale.Max + scale.Step / 2; value += scale.Step)
            axis = Math.Max(axis, Text(scale.Label(value), 11, Brushes.Black).Width);

        var left = Math.Ceiling(axis + LabelGap);
        return new Rect(left, TopSpace, Math.Max(1, ActualWidth - left - 4), Math.Max(1, ActualHeight - TopSpace - AxisHeight));
    }

    private static int IndexOfMax(IReadOnlyList<double> values)
    {
        var best = 0;
        for (var i = 1; i < values.Count; i++)
        {
            if (values[i] > values[best])
                best = i;
        }

        return best;
    }

    private static StreamGeometry RoundedTop(Rect rect, double radius)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var corner = new Size(radius, radius);
            context.BeginFigure(rect.BottomLeft, isFilled: true, isClosed: true);
            context.LineTo(new Point(rect.Left, rect.Top + radius), false, false);
            context.ArcTo(new Point(rect.Left + radius, rect.Top), corner, 0, false, SweepDirection.Clockwise, false, false);
            context.LineTo(new Point(rect.Right - radius, rect.Top), false, false);
            context.ArcTo(new Point(rect.Right, rect.Top + radius), corner, 0, false, SweepDirection.Clockwise, false, false);
            context.LineTo(rect.BottomRight, false, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static double Snap(double value) => Math.Floor(value) + 0.5;

    private Brush Token(string key) => (Brush)FindResource(key);

    private Pen Hairline(string key) => new(Token(key), 1);

    private FormattedText Text(string text, double size, Brush brush, bool strong = false) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
        size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
