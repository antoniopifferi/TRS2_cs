using CommunityToolkit.Mvvm.ComponentModel;
using ScottPlot.Plottables;
using System;
using System.Windows.Controls;

namespace TRS2
{
    // row of Step/Trim table (WPF binding needs properties: [ObservableProperty] generates them)
    public partial class StepTrimRow(int number) : ObservableObject {
        public int Number { get; } = number;
        [ObservableProperty] private double step;
        [ObservableProperty] private int trim;
    }

    // row of Loop table
    public partial class LoopRow(int number) : ObservableObject {
        public int Number { get; } = number;
        [ObservableProperty] private int actual;
    }

    // row of ROI results table (output only, never saved)
    public partial class RoiRow(int number) : ObservableObject {
        public int Number { get; } = number;
        [ObservableProperty] private long area;
        [ObservableProperty] private uint max;
        [ObservableProperty] private double peak;
        [ObservableProperty] private double width;
    }

    public partial class DisplayPage : Page
    {
        private readonly StepTrimRow[] rows = [.. Enumerable.Range(1, Konst.MAX_STEP).Select(i => new StepTrimRow(i))];
        private readonly LoopRow[] loopRows = [.. Enumerable.Range(1, Konst.MAX_LOOP).Select(i => new LoopRow(i))];
        private readonly RoiRow[] roiRows = [.. Enumerable.Range(1, Konst.MAX_ROI).Select(i => new RoiRow(i))];

        private double[] x = [];
        private readonly double[][] y = new double[Konst.MAX_CURVE][];
        private readonly Scatter?[] points = new Scatter?[Konst.MAX_CURVE];

        private readonly ScottPlot.Color[] colors = [
            ScottPlot.Colors.Yellow,
            ScottPlot.Colors.Red,
            ScottPlot.Colors.Blue,
            ScottPlot.Colors.Green,
            ScottPlot.Colors.Orange,
            ScottPlot.Colors.Purple,
            ScottPlot.Colors.Cyan,
            ScottPlot.Colors.Magenta,
            ScottPlot.Colors.Lime,
            ScottPlot.Colors.Gold,
            ScottPlot.Colors.Pink,
            ScottPlot.Colors.Brown,
            ScottPlot.Colors.Teal,
            ScottPlot.Colors.Violet,
            ScottPlot.Colors.Coral,
            ScottPlot.Colors.SkyBlue
        ];

        private int numPages;
        private bool initialized;

        public DisplayPage()
        {
            InitializeComponent();

            StepTrimGrid.ItemsSource = rows;
            LoopGrid.ItemsSource = loopRows;
            RoiResultGrid.ItemsSource = roiRows;
            ZoomCombo.ItemsSource = new[] { new KeyValuePair<int, string>(-1, "NONE") }
                .Concat(Enumerable.Range(0, Konst.MAX_ROI).Select(i => new KeyValuePair<int, string>(i, $"{i + 1}"))).ToList();

            Display.InitRequested += InitDisplay;
            Display.Updated += UpdatePlot;
            Display.TextRequested += AddText;
            Display.StepUpdated += UpdateStep;
            Display.TrimUpdated += UpdateTrim;
            Display.LoopUpdated += UpdateLoop;
            Display.RoiUpdated += UpdateRoi;
        }

        private void InitDisplay()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(InitDisplay);
                return;
            }

            initialized = false;
            //DisplayText.Clear();
            PlotView.Plot.Clear();
            x = new double[Run.data!.NumBins];

            for (int page = 0; page < points.Length; page++)
            {
                points[page] = null;
                y[page] = null!;
            }

            numPages = Math.Min(Run.data.NumPages, Konst.MAX_CURVE);

            for (int i = 0; i < x.Length; i++)
                x[i] = i * Set.Spc.BinWidth;

            for (int page = 0; page < numPages; page++)
            {
                y[page] = new double[x.Length];

                for (int i = 0; i < y[page].Length; i++)
                    y[page][i] = double.NaN;

                points[page] = PlotView.Plot.Add.ScatterPoints(x, y[page]);
                points[page]!.Color = colors[page];
                points[page]!.MarkerSize = 3;
            }

            PlotView.Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
            {
                MinorTickGenerator = new ScottPlot.TickGenerators.LogDecadeMinorTickGenerator(),
                IntegerTicksOnly = true,
                LabelFormatter = v => $"1E{v:0}"
            };

            PlotView.Plot.Axes.SetLimitsY(0, 6);
            PlotView.Plot.Axes.SetLimitsX(0, (x.Length - 1) * Set.Spc.BinWidth);
            PlotView.Plot.Title("Histogram");
            PlotView.Plot.XLabel("Time (ps)");
            PlotView.Plot.YLabel("Counts");

            PlotView.Plot.FigureBackground.Color = ScottPlot.Colors.White;
            PlotView.Plot.DataBackground.Color = ScottPlot.Colors.Black;
            PlotView.Plot.Axes.Color(ScottPlot.Colors.Black);

            PlotView.Plot.Grid.XAxisStyle.MajorLineStyle.Color = ScottPlot.Colors.White;
            PlotView.Plot.Grid.YAxisStyle.MajorLineStyle.Color = ScottPlot.Colors.White;
            PlotView.Plot.Grid.YAxisStyle.MajorLineStyle.Width = 1.5f;
            PlotView.Plot.Grid.YAxisStyle.MinorLineStyle.Color = ScottPlot.Colors.White.WithOpacity(.45);
            PlotView.Plot.Grid.YAxisStyle.MinorLineStyle.Width = 1;

            PlotView.Plot.Axes.Left.MajorTickStyle.Length = 8;
            PlotView.Plot.Axes.Left.MajorTickStyle.Width = 2;
            PlotView.Plot.Axes.Left.MinorTickStyle.Length = 4;
            PlotView.Plot.Axes.Left.MinorTickStyle.Width = 1;

            initialized = true;
            PlotView.Refresh();
        }

        private void UpdatePlot(ReadOnlyMemory<uint> data)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => UpdatePlot(data));
                return;
            }

            if (!initialized)
                return;

            ReadOnlySpan<uint> values = data.Span;

            lock (PlotView.Plot.Sync)
            {
                for (int page = 0; page < numPages; page++)
                {
                    double[] pageY = y[page]!;
                    int offset = page * x.Length;
                    int count = offset < values.Length ? Math.Min(x.Length, values.Length - offset) : 0;

                    for (int i = 0; i < count; i++)
                    {
                        uint value = values[offset + i];
                        pageY[i] = value > 0 ? Math.Log10(value) : double.NaN;
                    }

                    for (int i = count; i < pageY.Length; i++)
                        pageY[i] = double.NaN;
                }
            }

            PlotView.Refresh();
        }

        private void AddText(string text, bool appendNewLine = true)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => AddText(text, appendNewLine));
                return;
            }
            DisplayText.AppendText(appendNewLine ? text + Environment.NewLine : text);
            DisplayText.ScrollToEnd();
        }

        private void UpdateStep(int i, double value) => Dispatcher.BeginInvoke(() => rows[i].Step = value);
        private void UpdateTrim(int i, int value) => Dispatcher.BeginInvoke(() => rows[i].Trim = value);
        private void UpdateLoop(int i, int value) => Dispatcher.BeginInvoke(() => loopRows[i].Actual = value);

        private void UpdateRoi(Display.RoiResult[] res, int zoom) => Dispatcher.BeginInvoke(() => {
            for (int i = 0; i < res.Length; i++) {
                roiRows[i].Area = res[i].Area; roiRows[i].Max = res[i].Max;
                roiRows[i].Peak = res[i].Peak; roiRows[i].Width = res[i].Width;
            }
            bool z = zoom >= 0 && zoom < res.Length;
            ZoomArea.Text = z ? res[zoom].Area.ToString() : "0";
            ZoomWidth.Text = z ? res[zoom].Width.ToString("F1") : "0.0";
        });

        private void Continue(object sender, System.Windows.RoutedEventArgs e)
        {
            Set.Display.Continue = true;
        }

        private void Abort(object sender, System.Windows.RoutedEventArgs e)
        {
            Run.Abort = true;
        }
    }
}