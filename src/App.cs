// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyTitle("NiftyOpti")]
[assembly: AssemblyProduct("NiftyOpti")]
[assembly: AssemblyCompany("Nifty Development Business Incorporation")]
[assembly: AssemblyCopyright("© 2026 Nifty Development Business Incorporation")]
[assembly: AssemblyDescription("Nifty Suite · Gestion du démarrage de Windows")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NiftyOpti
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            try
            {
                var app = new Application();
                var sources = Source.Windows();
                var log = new History(HistoryFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), sources);
                var desktop = new Desktop(sources, log);
                app.Run(desktop.Window);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Impossible d’ouvrir NiftyOpti.\n\n" + ex.GetBaseException().Message, "NiftyOpti",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal static string HistoryFolder(string local)
        {
            string current = Path.Combine(local, "NiftyOpti", "Historique");
            string previous = Path.Combine(local, "GrandHelp", "Historique");
            return !Directory.Exists(current) && Directory.Exists(previous) ? previous : current;
        }
    }

    internal sealed class AppRow
    {
        public Entry App { get; private set; }
        public BitmapSource Icon { get; private set; }
        public bool Active { get { return App.Enabled == true; } }
        public bool Missing { get { return App.Missing; } }
        public bool Editable { get { return App.Editable; } }
        public bool WindowsControl { get { return App.Task != null && !App.Task.Managed && App.Alert == null; } }
        public string WindowsLabel { get { return "Gérer le démarrage de " + App.Name + " dans les paramètres Windows"; } }
        public string AdviceLabel { get { return App.Finding.Label; } }
        public string Explanation { get { return App.Finding.Explanation; } }
        public string AdviceColor
        {
            get
            {
                if (App.Finding.Level == Advice.Alert) return "#FF9299";
                if (App.Finding.Level == Advice.Review) return "#FFBC78";
                if (App.Finding.Level == Advice.Keep) return "#75DCBF";
                if (App.Finding.Automatic) return "#C3B4FF";
                if (App.Finding.Level == Advice.Choose || App.Finding.Level == Advice.Suggest) return "#BCC8F7";
                return "#EEC083";
            }
        }
        public string Initial { get { return StringInfo.GetNextTextElement(App.Name).ToUpperInvariant(); } }
        public Visibility PickVisibility { get; set; }
        private bool chosen;
        internal Action SelectionChanged;
        public bool Chosen
        {
            get { return chosen; }
            set { chosen = value && Active && Editable; if (SelectionChanged != null) SelectionChanged(); }
        }
        public string SwitchLabel { get { return App.Action + " le démarrage de " + App.Name; } }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, out IntPtr large, IntPtr small, uint count);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        internal AppRow(Entry entry)
        {
            App = entry;
            if (entry.Task != null)
            {
                Icon = PackageIcon(entry.Task.Logo);
                if (Icon != null) return;
            }
            if (entry.Missing || !Entry.LocalFile(entry.FilePath) || !entry.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
            IntPtr icon = IntPtr.Zero;
            try
            {
                if (ExtractIconEx(entry.FilePath, 0, out icon, IntPtr.Zero, 1) != 1 || icon == IntPtr.Zero) return;
                Icon = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                Icon.Freeze();
            }
            catch (Exception) { Icon = null; }
            finally { if (icon != IntPtr.Zero) DestroyIcon(icon); }
        }

        private static BitmapSource PackageIcon(string path)
        {
            if (!Entry.LocalFile(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Length > 4 * 1024 * 1024) return null;
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.StreamSource = stream;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = 40;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch (Exception) { return null; }
        }

        internal bool HasText(string text)
        {
            return Contains(App.Name, text) || Contains(App.Publisher, text) || Contains(App.Key, text) ||
                Contains(App.Scope, text) || Contains(App.Origin, text) || Contains(App.FileDescription ?? "", text) ||
                Contains(App.FilePath ?? "", text) || (App.Task != null && Contains(App.Task.Family, text)) ||
                Contains(App.Finding.Identification, text) || Contains(AdviceLabel, text);
        }

        internal static bool Contains(string value, string text)
        {
            return CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, text,
                CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase) >= 0;
        }
    }

    internal sealed class Inventory
    {
        internal readonly List<Entry> Apps = new List<Entry>();
        internal readonly List<string> Errors = new List<string>();
        internal readonly List<AppRow> Rows;
        internal readonly List<Change> Changes;
        internal readonly RestorePlan Recovery;
        internal readonly DateTime Checked;
        internal readonly Defender Protection;

        internal Inventory(Source[] sources, History log)
        {
            foreach (var source in sources) source.Scan(Apps, Errors);
            Protection = Defender.Read();
            foreach (var entry in Apps) entry.Finding = Finding.Inspect(entry, Protection);
            var historyErrors = new List<string>();
            Changes = log.Read(Apps, historyErrors);
            Recovery = log.Preview(Changes, historyErrors);
            Errors.AddRange(historyErrors);
            Rows = Apps.Select(x => new AppRow(x)).ToList();
            Checked = DateTime.Now;
        }
    }

    internal partial class Desktop
    {
        internal readonly Window Window;
        private readonly Source[] sources;
        private readonly History log;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        internal Inventory Data { get; private set; }
        private bool historyTab, byName, reverse, refreshing, openedSettings;
        private string startupQuery = "", historyQuery = "";
        private Action confirm;
        private IInputElement oldFocus;

        internal T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
        private void Show(string name, bool show) { Find<UIElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
        private void Text(string name, string text) { Find<TextBlock>(name).Text = text; }
        private bool Checked(string name) { return Find<RadioButton>(name).IsChecked == true; }
        private bool Modal { get { return Find<Border>("Overlay").Visibility == Visibility.Visible; } }
        private TextBox Search { get { return Find<TextBox>("Query"); } }
        private ScrollViewer Scroll { get { return Find<ScrollViewer>("Scroll"); } }

        private static object Load(string name)
        {
            using (var stream = typeof(Desktop).Assembly.GetManifestResourceStream(name + ".xaml"))
                return XamlReader.Load(stream);
        }

        private void LoadOptionalArtwork()
        {
            using (var stream = typeof(Desktop).Assembly.GetManifestResourceStream("illustration.png"))
            {
                if (stream == null) return;
                Find<Image>("Artwork").Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
        }

        internal Desktop(Source[] locations, History history)
        {
            sources = locations;
            log = history;
            Window = (Window)Load("Main");
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width - 30);
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height - 30);
            WindowChrome.SetWindowChrome(Window, new WindowChrome {
                CaptionHeight = 53, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false
            });
            Window.StateChanged += delegate {
                bool full = Window.WindowState == WindowState.Maximized;
                Find<Grid>("Root").Margin = new Thickness(full ? SystemParameters.ResizeFrameVerticalBorderWidth + 4 : 0);
                Find<Button>("Max").ToolTip = full ? "Restaurer" : "Agrandir";
                Text("MaxGlyph", full ? "\uE923" : "\uE922");
            };
            using (var stream = typeof(Desktop).Assembly.GetManifestResourceStream("Logo.png"))
            {
                var target = Find<ContentControl>("Logo");
                if (stream == null) target.Content = Load("Logo");
                else
                {
                    var image = new Image { Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                    target.Content = image;
                }
            }
            LoadOptionalArtwork();
            Window.AddHandler(Button.ClickEvent, new RoutedEventHandler(Click));
            Window.PreviewKeyDown += OnKey;
            Search.TextChanged += delegate { Filter(true); };
            Find<TextBox>("LibraryQuery").TextChanged += delegate { FilterLibrary(); };
            foreach (var filter in new[] { "All", "On", "Off", "Review" })
                Find<RadioButton>(filter).Checked += delegate { Filter(true); };
            Find<RadioButton>("HomeTab").Checked += delegate { SelectTab(false); };
            Find<RadioButton>("StartupTab").Checked += delegate { SelectTab(false); };
            Find<RadioButton>("HistoryTab").Checked += delegate { SelectTab(true); };
            SelectTab(false);
            Window.Loaded += delegate { RefreshAsync(); CheckOnLaunch(); };
            Window.Activated += delegate {
                if (openedSettings && !Modal) { openedSettings = false; RefreshAsync(); }
            };
            timer.Tick += delegate { HideNotice(); };
            Window.Closed += delegate { timer.Stop(); };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { if (busy) e.Cancel = true; };
        }

        private void SelectTab(bool showHistory)
        {
            if (historyTab) historyQuery = Search.Text;
            else startupQuery = Search.Text;
            historyTab = showHistory;
            picking = false;
            HideNotice();
            Text("Heading", historyTab ? "Historique" : "Applications au démarrage");
            Show("AppHeader", !historyTab);
            Show("FilterBox", !historyTab);
            Show("HistoryHeader", historyTab);
            Show("HistoryCount", historyTab);
            Show("HistoryStatus", historyTab);
            Show("RestoreInitial", historyTab);
            Search.Text = historyTab ? historyQuery : startupQuery;
            HomeView();
            Filter(true);
        }

        internal void Display(Inventory inventory)
        {
            Data = inventory;
            Text("TotalCount", Data.Apps.Count.ToString());
            Text("OnCount", Data.Apps.Count(x => x.Enabled == true).ToString());
            Text("OffCount", Data.Apps.Count(x => x.Enabled == false).ToString());
            Text("ReviewCount", Data.Apps.Count(x => x.Finding.NeedsReview).ToString());
            Text("HistoryCount", Data.Changes.Count + (Data.Changes.Count > 1 ? " modifications" : " modification"));
            Text("HistoryStatus", Data.Recovery.Status);
            bool issue = Data.Errors.Count > 0;
            Text("ReportText", (issue ? "Analyse partielle" : "Actualisé") + " à " + Data.Checked.ToString("HH:mm:ss"));
            Text("ReportIcon", issue ? "\uE7BA" : "\uE930");
            Find<TextBlock>("ReportIcon").Foreground = issue ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(105, 212, 184));
            HomeView();
            Filter(false);
        }

        private async void RefreshAsync()
        {
            if (refreshing || Modal) return;
            refreshing = true;
            Find<Grid>("Home").IsEnabled = false;
            Find<StackPanel>("StartActions").IsEnabled = false;
            Find<Button>("Refresh").IsEnabled = false;
            Find<Button>("RestoreInitial").IsEnabled = false;
            Find<ItemsControl>("Rows").IsEnabled = false;
            Text("ReportText", "Actualisation…");
            try { Display(await Task.Run(() => new Inventory(sources, log))); }
            catch (Exception ex)
            {
                Text("ReportText", "Lecture interrompue");
                Dialog("Lecture impossible", ex.GetBaseException().Message, null, null, null);
            }
            finally
            {
                Find<Button>("Refresh").IsEnabled = true;
                Find<Button>("RestoreInitial").IsEnabled = true;
                Find<Grid>("Home").IsEnabled = true;
                Find<StackPanel>("StartActions").IsEnabled = true;
                Find<ItemsControl>("Rows").IsEnabled = true;
                refreshing = false;
            }
        }

        private void Filter(bool reset)
        {
            var query = Search.Text.Trim();
            Show("Placeholder", Search.Text.Length == 0);
            Show("Clear", Search.Text.Length > 0);
            if (Data == null) return;
            var list = Find<ItemsControl>("Rows");
            list.ItemTemplate = (DataTemplate)Window.FindResource(historyTab ? "HistoryRow" : "AppRow");
            if (historyTab)
            {
                list.ItemsSource = Data.Changes.Where(x => AppRow.Contains(x.Name, query) || AppRow.Contains(x.Operation, query)).ToList();
            }
            else
            {
                var matches = Data.Rows.Where(x => x.HasText(query));
                if (Checked("Review"))
                    matches = matches.Where(x => x.App.Finding.NeedsReview);
                else if (!Checked("All"))
                {
                    bool desired = Checked("On");
                    matches = matches.Where(x => x.App.Enabled == desired);
                }
                if (byName)
                    matches = reverse ? matches.OrderByDescending(x => x.App.Name) : matches.OrderBy(x => x.App.Name);
                else if (Checked("Review") && !reverse)
                    matches = matches.OrderByDescending(x => x.App.Alert != null)
                        .ThenByDescending(x => x.App.Finding.Level == Advice.Review)
                        .ThenByDescending(x => x.Active).ThenBy(x => x.App.Name);
                else
                    matches = matches.OrderBy(x => !x.App.Enabled.HasValue ? 2 : x.Active == reverse ? 1 : 0)
                                     .ThenBy(x => !x.Editable).ThenBy(x => x.App.Name);
                list.ItemsSource = matches.ToList();
                Text("NameArrow", byName ? (reverse ? "\uE74B" : "\uE74A") : "");
                Text("StateArrow", byName ? "" : (reverse ? "\uE74A" : "\uE74B"));
            }
            if (reset) Scroll.ScrollToTop();
            Show("Empty", list.Items.Count == 0);
            if (list.Items.Count != 0) return;
            if (!historyTab && Checked("Review") && query.Length == 0)
            {
                Text("EmptyIcon", "\uE930");
                Text("EmptyTitle", "Aucune entrée à examiner");
                Text("EmptyHint", "Ce filtre ne remplace pas une analyse antivirus.");
                return;
            }
            bool filtered = query.Length > 0 || (!historyTab && !Checked("All"));
            Text("EmptyIcon", filtered ? "\uE721" : historyTab ? "\uE81C" : "\uE9D9");
            Text("EmptyTitle", filtered ? "Aucun résultat" : historyTab ? "Aucune modification" : "Aucune application détectée");
            Text("EmptyHint", filtered ? "Essaie un autre nom ou change de filtre." :
                historyTab ? "Tes réglages seront sauvegardés avant le premier changement." : "Consulte aussi les paramètres de démarrage Windows.");
        }
    }
}
