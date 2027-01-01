using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    public partial class MainWindow : Window
    {
        public static MainWindow I; public Settings S; public List<AudioDevice> Devices = new List<AudioDevice>();
        public readonly List<ConfigDoc> Docs = new List<ConfigDoc>(); public ConfigDoc Cur;
        readonly Dictionary<ConfigDoc, ListBox> lists = new Dictionary<ConfigDoc, ListBox>(); readonly Dictionary<ConfigLine, Process> vst = new Dictionary<ConfigLine, Process>();
        readonly Grid root = new Grid(); public readonly Backdrop Back = new Backdrop(); readonly DockPanel shell = new DockPanel(); readonly ContentControl page = new ContentControl(), listHost = new ContentControl();
        readonly StackPanel tabs = Ui.H(); readonly ScrollViewer tabScroll = new ScrollViewer(); readonly TextBlock toast = Ui.Text("", "Muted"); readonly DispatcherTimer toastT = new DispatcherTimer(), setT = new DispatcherTimer(), saveT = new DispatcherTimer(), measT = new DispatcherTimer(), calcT = new DispatcherTimer();
        readonly ResponseGraph graph = new ResponseGraph(); readonly Grid eq = new Grid(); readonly Border dropLine = new Border(); FrameworkElement analysis; GridSplitter split;
        readonly ToggleButton[] pageTabs = new ToggleButton[5]; FrameworkElement[] pages = new FrameworkElement[5]; BoardPage boardP; MixPage mixP; public Mixer Mix; public FpsCounter Fps; public AudioPage AudioP; public SettingsPage SettingsP;
        TextBlock peak = Ui.Text("–"), lat = Ui.Text("–"), init = Ui.Text("–"), cpu = Ui.Text("–"), note = Ui.Wrap(""); ComboBox chanBox, devBox; Button undoB, redoB; CheckBox instantC; int calcGen; bool measuring, asking, fillDev; DateTime devTime;

        public MainWindow(Settings s)
        {
            I = this; S = s; Title = "APO Studio"; Width = s.W; Height = s.H; MinWidth = 760; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen; if (s.Maximized) WindowState = WindowState.Maximized;
            UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true; this.Res(BackgroundProperty, "Window").Res(ForegroundProperty, "Text").Res(FontFamilyProperty, "Font"); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Handle, Int32Rect.Empty, null); } catch (ArgumentException) { }
            LoadDevices(); root.Children.Add(Back); root.Children.Add(shell); shell.Menu(PageMenu); Content = root;
            FrameworkElement m = MenuBar(), t = ToolBar(); DockPanel.SetDock(m, Dock.Top); DockPanel.SetDock(t, Dock.Top); shell.Children.Add(m); shell.Children.Add(t); shell.Children.Add(page); BuildEq(); pages[0] = eq;
            toastT.Interval = TimeSpan.FromSeconds(6); toastT.Tick += delegate { toastT.Stop(); toast.Text = ""; }; setT.Interval = TimeSpan.FromMilliseconds(300); setT.Tick += delegate { FlushSettings(); }; saveT.Interval = TimeSpan.FromMilliseconds(120); saveT.Tick += delegate { saveT.Stop(); AutoSave(); };
            measT.Interval = TimeSpan.FromMilliseconds(450); measT.Tick += delegate { measT.Stop(); RunMeasure(); }; calcT.Interval = TimeSpan.FromMilliseconds(25); calcT.Tick += delegate { calcT.Stop(); Calc(); };
            ApplyTheme(); SourceInitialized += delegate { Theming.TitleBar(this, S.Theme); Theming.Glass(this, S.Theme); }; Activated += delegate { UpdatePause(); CheckDisk(); }; Deactivated += delegate { UpdatePause(); }; StateChanged += delegate { if (WindowState != WindowState.Minimized) wasMax = WindowState == WindowState.Maximized; else if (S.TrayMin) Dispatcher.BeginInvoke((Action)(() => { if (WindowState == WindowState.Minimized && IsVisible) ToTray(); })); UpdatePause(); };
            PreviewKeyDown += Keys; DragOver += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } }; Drop += FilesDropped; Closing += OnClosing;
            IsVisibleChanged += delegate { UpdatePause(); }; UpdatePause(); Mix = new Mixer(); Fps = new FpsCounter(this); PreviewMouseMove += (o, e) => Back.Live.Mouse(e.GetPosition(Back), false); PreviewMouseDown += (o, e) => Back.Live.Mouse(e.GetPosition(Back), true); MouseLeave += delegate { Back.Live.Mouse(new Point(-999, -999), false); };
            OpenInitial(); Go(Env.Installed ? 0 : 2); if (Directory.Exists(Env.ConfigDir)) try { ToolsFile.WriteMic(S.Audio); } catch (IOException) { } catch (UnauthorizedAccessException) { } ToolsFile.FreshMusic(S); RemoteAuto(); Hot = new Quick(this); Up = new Updater(this); Mix.Set(S.Apps, BoardTab().SendId); Play = new Games(this); Ready = true;
        }

        public Quick Hot; public bool Ready, Leaving, Again; public Updater Up;
        public AudioPage AudioTab() { if (AudioP == null) pages[1] = AudioP = new AudioPage(this); return AudioP; }
        bool wasMax;
        /// Hides the window. The app goes on from its icon next to the clock.
        void ToTray() { Remember(); Hide(); if (AudioP != null) AudioP.Active(false); UpdatePause(); Hot.Hidden(); FlushSettings(); }
        public void Reveal() { Show(); if (WindowState == WindowState.Minimized) WindowState = wasMax ? WindowState.Maximized : WindowState.Normal; Activate(); if (AudioP != null) AudioP.Active(page.Content == AudioP); if (missed) { missed = false; Remeasure(); } }
        public void Exit() { if (!IsVisible && Docs.Any(d => d.Dirty)) Reveal(); Leaving = true; Close(); }
        public BoardPage BoardTab() { if (boardP == null) pages[3] = boardP = new BoardPage(this); return boardP; }
        public MixPage MixTab() { if (mixP == null) pages[4] = mixP = new MixPage(this); return mixP; }
        /// Hands the mixer the current choices and saves them.
        public void MixChanged() { Mix.Set(S.Apps, BoardTab().SendId); BoardTab().Care(); SaveSettings(); }
        public void MixRedraw() { if (mixP != null) mixP.Redraw(); if (boardP != null) boardP.MusicShow(); } public void BoardRedraw() { if (page.Content == boardP && boardP != null) boardP.Build(); }
        public void ReloadDevices()
        {
            string was = string.Join("|", Devices.Select(d => d.Id + d.Default)); LoadDevices(); if (devBox == null || was == string.Join("|", Devices.Select(d => d.Id + d.Default))) return;
            fillDev = true; devBox.Items.Clear(); foreach (AudioDevice d in Devices) devBox.Items.Add(d); devBox.SelectedItem = Dev; fillDev = false; if (chanBox != null) Channels();
        }
        /// Cheap enough for a hotkey: looks again only when the list is a few seconds old.
        public void FreshDevices() { if ((DateTime.UtcNow - devTime).TotalSeconds > 2) ReloadDevices(); }
        void LoadDevices() { devTime = DateTime.UtcNow; try { Devices = Audio.Devices(); } catch (System.Runtime.InteropServices.COMException) { Devices = new List<AudioDevice>(); } }
        public AudioDevice Dev { get { return Devices.FirstOrDefault(d => d.Guid == S.Device) ?? Devices.FirstOrDefault(d => d.ApoInstalled) ?? Devices.FirstOrDefault(d => d.Default && !d.Input) ?? Devices.FirstOrDefault(); } }
        void UpdatePause() { Back.Pause(!IsVisible || WindowState == WindowState.Minimized || (S.Theme.PauseUnfocused && !IsActive)); }
        public void ApplyTheme() { Theming.Apply(S.Theme); Theming.TitleBar(this, S.Theme); Theming.Glass(this, S.Theme); Back.Set(S.Theme); if (Back.Error != "") Say(Back.Error, true); double z = Num.Clamp(S.Theme.Scale, 0.8, 1.6); MinWidth = Math.Max(760, Math.Min(760 * z, SystemParameters.WorkArea.Width)); shell.LayoutTransform = z == 1 ? null : new ScaleTransform(z, z); graph.InvalidateVisual(); foreach (Visual v in All(shell)) { Knob k = v as Knob; if (k != null) k.InvalidateVisual(); GraphicEqView g = v as GraphicEqView; if (g != null) g.InvalidateVisual(); } }
        static IEnumerable<Visual> All(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { DependencyObject c = VisualTreeHelper.GetChild(d, i); if (c is Visual) yield return (Visual)c; foreach (Visual x in All(c)) yield return x; } }
        public void Say(string s, bool warn = false) { toast.Text = s; toast.ToolTip = s; toast.Res(TextBlock.ForegroundProperty, warn ? "Warn" : "Muted"); toastT.Stop(); toastT.Start(); }
        public bool CopyText(string s) { try { Clipboard.SetDataObject(s, true); return true; } catch (System.Runtime.InteropServices.ExternalException) { Say("The clipboard is busy. Try again.", true); return false; } }
        public string ClipText() { try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (System.Runtime.InteropServices.ExternalException) { Say("The clipboard is busy. Try again.", true); return ""; } }

        // ---------- chrome ----------
        /// The pages from left to right, unless they were rearranged.
        static readonly int[] Order = { 0, 1, 4, 3, 2 };
        FrameworkElement MenuBar()
        {
            DockPanel d = new DockPanel(); d.Margin(6, 4, 8, 4); StackPanel left = topTabs = Ui.H(); string[] n = pageNames, icon = { "\uE9E9", "\uE767", "\uE713", "\uE8D6", "\uE74C" }; List<UIElement> icons = new List<UIElement>();
            foreach (int i in Order) { int k = i; Tgl t = new Tgl(); TextBlock g = Ui.Glyph(icon[i], 14); g.Margin = new Thickness(0, 0, 7, 0); icons.Add(g); t.Content = Ui.H(g, Ui.Text(n[i])); t.Named(n[i]); t.Uid = n[i]; t.SetResourceReference(StyleProperty, "PageTab"); t.Toggled += delegate { Go(k); }; pageTabs[i] = t; t.Menu(q => TabMenu(q, k)); left.Children.Add(t); }
            TopOrder(); DockPanel.SetDock(left, Dock.Left); d.Children.Add(left); d.SizeChanged += delegate { foreach (UIElement g in icons) g.Visibility = d.ActualWidth < 860 ? Visibility.Collapsed : Visibility.Visible; };
            // one menu instead of a second row of words next to the pages
            Menu m = new Menu(); m.VerticalAlignment = VerticalAlignment.Center; TextBlock bars = Ui.Glyph("\uE700", 14); bars.Margin = new Thickness(0, 0, 7, 0); MenuItem top = new MenuItem { Header = Ui.H(bars, new AccessText { Text = "_Menu", VerticalAlignment = VerticalAlignment.Center }) }; top.Named("Menu"); m.Items.Add(top);
            top.Items.Add(Ui.Sub("_File", Ui.Item("New", New, "Ctrl+N"), Ui.Item("Open…", OpenDialog, "Ctrl+O"), Ui.Item("Save", () => { Commit(); Save(Cur); }, "Ctrl+S"), Ui.Item("Save as…", () => SaveAs(Cur)), new Separator(), Ui.Item("Open config folder", () => Shell(Env.ConfigDir)), Ui.Item("Open backups folder", () => { Directory.CreateDirectory(Backup.Dir); Shell(Backup.Dir); })));
            top.Items.Add(editMenu = Ui.Sub("_Edit", Ui.Item("Undo", () => { if (Cur != null) Cur.Undo(); }, "Ctrl+Z"), Ui.Item("Redo", () => { if (Cur != null) Cur.Redo(); }, "Ctrl+Y"), new Separator(), Ui.Item("Cut", CutRows, "Ctrl+X"), Ui.Item("Copy", CopyRows, "Ctrl+C"), Ui.Item("Paste", PasteRows, "Ctrl+V"), Ui.Item("Delete", DeleteRows, "Del"), Ui.Item("Select all", () => { if (Cur != null) lists[Cur].SelectAll(); }, "Ctrl+A"), new Separator(), Ui.Item("Paste AutoEq or REW filters", ImportFilters)));
            top.Items.Add(Ui.Sub("_View", Ui.Item("Show or hide analysis panel", () => { S.ShowAnalysis = !S.ShowAnalysis; ShowAnalysis(); }), Ui.Item("Simple view on or off", () => SimpleView(!S.Simple)), new Separator(), Ui.Item("Search settings and sounds", () => { Go(2); SettingsP.FocusSearch(); }, "Ctrl+F")));
            top.Items.Add(Ui.Sub("_Tools", Ui.Item("Get plugins…", () => { Go(2); SettingsP.Show("Plugins"); }), Ui.Item("Colors and background…", () => { Go(2); SettingsP.Show("Appearance"); }), new Separator(), Ui.Item("Choose which devices use the equalizer…", DeviceSelector), Ui.Item("Open the original editor", OriginalEditor)));
            top.Items.Add(Ui.Sub("_Help", Ui.Item("First-start guide", Guide), Ui.Item("What's new", () => WhatsNew()))); top.Items.Add(new Separator()); top.Items.Add(Ui.Item("Arrange this page…", ArrangeSheet)); top.Items.Add(Ui.Item("Exit", Exit));
            DockPanel.SetDock(m, Dock.Right); d.Children.Add(m); if (Support.Ready) { TextBlock heart = Ui.Glyph("\uEB52", 12); heart.Res(TextBlock.ForegroundProperty, "Accent"); heart.Margin = new Thickness(0, 0, 6, 0); Button give = Ui.Btn("", () => Shell(Support.Url), "Ghost"); give.Content = Ui.H(heart, Ui.Text("Support")); give.ToolTip = "Support the creator with a donation. Opens " + new Uri(Support.Url).Host + " in your browser."; give.Named("Support the creator"); give.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(give, Dock.Right); d.Children.Add(give.Margin(0, 0, 4, 0)); } toast.TextTrimming = TextTrimming.CharacterEllipsis; toast.TextAlignment = TextAlignment.Right; toast.Margin(16, 0, 12, 0); System.Windows.Automation.AutomationProperties.SetLiveSetting(toast, System.Windows.Automation.AutomationLiveSetting.Polite); d.Children.Add(toast); return d;
        }
        FrameworkElement ToolBar()
        {
            DockPanel d = new DockPanel(); d.Margin(8, 2, 8, 6); undoB = Ui.Icon("\uE7A7", "Undo (Ctrl+Z)", () => { if (Cur != null) Cur.Undo(); }); redoB = Ui.Icon("\uE7A6", "Redo (Ctrl+Y)", () => { if (Cur != null) Cur.Redo(); });
            instantC = Ui.Check("Instant mode", S.Instant, v => { S.Instant = v; if (v) foreach (ConfigDoc x in Docs.Where(q => q.Dirty && q.Path != null).ToList()) Save(x); }); instantC.ToolTip = "Save and hear every change right away"; instantC.Margin(10, 0, 0, 0);
            StackPanel left = Ui.H(Ui.Icon("\uE7C3", "New (Ctrl+N)", New, 15), Ui.Icon("\uE838", "Open (Ctrl+O)", OpenDialog, 15), Ui.Icon("\uE74E", "Save (Ctrl+S)", () => { Commit(); Save(Cur); }, 15), undoB, redoB, instantC); fileBar = left; DockPanel.SetDock(left, Dock.Left); d.Children.Add(left);
            devBox = Ui.Combo(Devices, Dev, o => { if (fillDev) return; S.Device = ((AudioDevice)o).Guid; Channels(); Recalc(); Remeasure(); }); devBox.MaxWidth = 300; devBox.Named("Device used for the analysis"); devBox.ToolTip = "Device used for the analysis graph";
            ComboBox lay = Ui.Combo(new object[] { "From device", "Mono", "Stereo", "Quadraphonic", "5.1 surround", "7.1 surround" }, S.Layout == "Stereo" ? "From device" : S.Layout, o => { S.Layout = (string)o; Channels(); Recalc(); Remeasure(); }); lay.Named("Channel configuration");
            layBar = Ui.H(Ui.Text("Channels:").Margin(12, 0, 6, 0), lay); StackPanel r = Ui.H(Ui.Text("Device:").Margin(0, 0, 6, 0), devBox, layBar); graphBar = r; DockPanel.SetDock(r, Dock.Right); d.Children.Add(r); toolBar = d; return d;
        }
        FrameworkElement toolBar, fileBar, graphBar, layBar; MenuItem editMenu; int at;
        /// Simple view shows the file buttons only on the page that uses them.
        void Bars() { bool all = !S.Simple || at == 0; toolBar.Visibility = fileBar.Visibility = graphBar.Visibility = editMenu.Visibility = all ? Visibility.Visible : Visibility.Collapsed; layBar.Visibility = S.Simple ? Visibility.Collapsed : Visibility.Visible; }
        public void SimpleView(bool on) { S.Simple = on; SaveSettings(); Bars(); if (SettingsP != null) SettingsP.Rebuild(); if (at == 3) BoardTab().Build(); if (at == 1) AudioTab().Redraw(); Say(on ? "Simple view is on." : "Showing every option."); }
        public void Go(int i)
        {
            at = i; Bars();
            if (pages[i] == null) { if (i == 1) AudioTab(); else if (i == 3) BoardTab(); else if (i == 4) MixTab(); else pages[2] = SettingsP = new SettingsPage(this); }
            page.Content = pages[i]; for (int k = 0; k < 5; k++) pageTabs[k].IsChecked = k == i; if (i == 3) boardP.Build(); if (boardP != null) boardP.Active(i == 3); if (mixP != null) mixP.Active(i == 4); if (AudioP != null) AudioP.Active(i == 1);
        }
        public static void Shell(string p) { try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception ex) { I.Say(ex.Message, true); } }
        public void DeviceSelector() { RunApo("DeviceSelector.exe"); }
        public void OriginalEditor() { RunApo("Editor.exe"); }
        void RunApo(string exe)
        {
            if (!Env.Installed) { Say("Equalizer APO is not installed.", true); return; }
            try { Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Env.InstallDir, exe)) { UseShellExecute = true, WorkingDirectory = Env.InstallDir }); } catch (System.ComponentModel.Win32Exception ex) { Say(ex.Message, true); }
        }

        // ---------- equalizer page ----------
        void BuildEq()
        {
            eq.Margin = new Thickness(8, 0, 8, 8); foreach (GridLength h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(S.AnalysisH) }) { RowDefinition r = new RowDefinition(); r.Height = h; eq.RowDefinitions.Add(r); } eq.RowDefinitions[1].MinHeight = 90;
            tabScroll.Content = tabs; tabScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden; tabScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; tabScroll.PreviewMouseWheel += (s, e) => { tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta); e.Handled = true; };
            DockPanel th = new DockPanel(); Button allT = null; allT = Ui.Icon("\uE70D", "All open files", () => { ContextMenu c = new ContextMenu(); foreach (ConfigDoc x in Docs) { ConfigDoc q = x; MenuItem mi = Ui.Item(Ui.Esc(q.Name), () => Select(q)); mi.IsChecked = q == Cur; c.Items.Add(mi); } Ui.Popup(allT, c); }, 11); DockPanel.SetDock(allT, Dock.Right); th.Children.Add(allT); th.Children.Add(tabScroll); th.Margin(0, 0, 0, 4); eq.Children.Add(th);
            Grid mid = new Grid(); dropLine.Height = 3; dropLine.VerticalAlignment = VerticalAlignment.Top; dropLine.Visibility = Visibility.Collapsed; dropLine.IsHitTestVisible = false; dropLine.Res(Border.BackgroundProperty, "Accent"); mid.Children.Add(listHost); mid.Children.Add(dropLine);
            DockPanel lp = new DockPanel(); Button add = null; add = Ui.Btn("+ Add", null); add.Click += delegate { ShowAddMenu(add, null); }; add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin(0, 6, 0, 0); DockPanel.SetDock(add, Dock.Bottom); lp.Children.Add(add); lp.Children.Add(mid); Grid.SetRow(lp, 1); eq.Children.Add(lp);
            split = new GridSplitter(); split.Height = 9; split.HorizontalAlignment = HorizontalAlignment.Stretch; split.ResizeBehavior = GridResizeBehavior.PreviousAndNext; split.Background = Brushes.Transparent; split.ToolTip = "Drag to resize"; Grid.SetRow(split, 2); eq.Children.Add(split);
            chanBox = new ComboBox(); chanBox.Named("Channel"); chanBox.SelectionChanged += delegate { if (chanBox.SelectedItem != null) { S.Channel = (string)chanBox.SelectedItem; Recalc(); Remeasure(); } };
            ComboBox from = Ui.Combo(new object[] { "config.txt", "Open file" }, S.StartFromCurrent ? "Open file" : "config.txt", o => { S.StartFromCurrent = (string)o == "Open file"; Recalc(); Remeasure(); }); from.Named("Start from"); CheckBox me = Ui.Check("Include plugins", S.Measure, v => { S.Measure = v; Recalc(); Remeasure(); }); me.ToolTip = "Measures the saved config.txt through Equalizer APO itself";
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); object[] rows = { "Start from:", from, "Channel:", chanBox, "", me, "Peak gain:", peak, "Latency:", lat, "Load time:", init, "CPU usage:", cpu };
            for (int i = 0; i < rows.Length / 2; i++) { g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); TextBlock l = Ui.Text((string)rows[i * 2], "Muted").Margin(0, 3, 10, 3); FrameworkElement v = (FrameworkElement)rows[i * 2 + 1]; v.Margin(0, 3, 0, 3); Grid.SetRow(l, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1); g.Children.Add(l); g.Children.Add(v); }
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Content = Ui.V(Ui.Text("Analysis panel", "Text", 13, true).Margin(0, 0, 0, 6), g, note.Margin(0, 6, 0, 0)); sv.Width = 218; sv.Margin(0, 0, 12, 0); DockPanel an = new DockPanel(); DockPanel.SetDock(sv, Dock.Left); an.Children.Add(sv); an.Children.Add(graph);
            Border b = new Border(); b.Child = an; b.Padding = new Thickness(12); b.BorderThickness = new Thickness(1); b.Res(Border.BackgroundProperty, "Panel").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Corner"); analysis = b; Grid.SetRow(b, 3); eq.Children.Add(b);
            graph.Change = (l, f) => { ConfigDoc d = DocOf(l); if (d != null) d.Edit(l, l.Compose(l.Enabled, f.ToString()), graph); }; graph.AddAt = (f, db) => AddRows(new[] { "Filter: ON PK Fc " + Num.F(f) + " Hz Gain " + Num.F(Num.Clamp(db, -30, 30), 1) + " dB Q 1" }, null); graph.ToolTip = null;
            Channels(); ShowAnalysis();
        }
        void ShowAnalysis() { if (!S.ShowAnalysis && analysis.Visibility == Visibility.Visible) S.AnalysisH = Math.Max(150, eq.RowDefinitions[3].Height.Value); analysis.Visibility = split.Visibility = S.ShowAnalysis ? Visibility.Visible : Visibility.Collapsed; eq.RowDefinitions[3].Height = new GridLength(S.ShowAnalysis ? Math.Max(150, S.AnalysisH) : 0); eq.RowDefinitions[3].MinHeight = S.ShowAnalysis ? 130 : 0; if (S.ShowAnalysis) { Recalc(); Remeasure(); } }
        string[] ChannelNames()
        {
            string l = S.Layout; if (l == "Stereo" || l == "From device") { int n = Dev == null ? 2 : Dev.Channels; l = n == 1 ? "Mono" : n == 4 ? "Quadraphonic" : n == 6 ? "5.1 surround" : n == 8 ? "7.1 surround" : "2"; }
            return l == "Mono" ? new[] { "C" } : l == "Quadraphonic" ? new[] { "L", "R", "RL", "RR" } : l == "5.1 surround" ? new[] { "L", "R", "C", "LFE", "SL", "SR" } : l == "7.1 surround" ? new[] { "L", "R", "C", "LFE", "RL", "RR", "SL", "SR" } : new[] { "L", "R" };
        }
        void Channels() { string[] c = ChannelNames(); string keep = c.Contains(S.Channel) ? S.Channel : c[0]; chanBox.Items.Clear(); foreach (string x in c) chanBox.Items.Add(x); chanBox.SelectedItem = keep; }

        ListBox ListFor(ConfigDoc d)
        {
            ListBox l = new ListBox(); l.SetResourceReference(StyleProperty, "Rows"); l.SelectionMode = SelectionMode.Extended; l.AlternationCount = 1000000; l.ItemsSource = d.Lines; l.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(RowView)) }; l.AllowDrop = true; l.Named("Rows of " + d.Name);
            l.DragOver += (s, e) => { if (!e.Data.GetDataPresent("aporows")) return; double y; DropIndex(l, e.GetPosition(l).Y, out y); dropLine.Margin = new Thickness(0, Math.Max(0, y - 2), 0, 0); dropLine.Visibility = Visibility.Visible; e.Effects = DragDropEffects.Move; e.Handled = true; ScrollViewer sv = All(l).OfType<ScrollViewer>().FirstOrDefault(); double p = e.GetPosition(l).Y; if (sv != null) { if (p < 24) sv.ScrollToVerticalOffset(sv.VerticalOffset - 12); else if (p > l.ActualHeight - 24) sv.ScrollToVerticalOffset(sv.VerticalOffset + 12); } };
            l.DragLeave += delegate { dropLine.Visibility = Visibility.Collapsed; }; l.Drop += (s, e) => { dropLine.Visibility = Visibility.Collapsed; if (!e.Data.GetDataPresent("aporows")) return; double y; int at = DropIndex(l, e.GetPosition(l).Y, out y); e.Handled = true; List<ConfigLine> sel = l.SelectedItems.Cast<ConfigLine>().ToList(); d.Move(sel, at); foreach (ConfigLine x in sel) l.SelectedItems.Add(x); };
            l.ContextMenuOpening += delegate { ContextMenu c = new ContextMenu(); c.Items.Add(Ui.Item("Cut", CutRows, "Ctrl+X")); c.Items.Add(Ui.Item("Copy", CopyRows, "Ctrl+C")); c.Items.Add(Ui.Item("Paste", PasteRows, "Ctrl+V")); c.Items.Add(Ui.Item("Duplicate", () => { List<ConfigLine> q = Selected(); if (q.Count > 0) AddRows(q.Select(x => x.Raw).ToArray(), q.Last()); })); c.Items.Add(new Separator()); c.Items.Add(Ui.Item("Turn selected on", () => Power(true))); c.Items.Add(Ui.Item("Turn selected off", () => Power(false))); c.Items.Add(new Separator()); c.Items.Add(Ui.Item("Delete", DeleteRows, "Del")); l.ContextMenu = c; }; l.ContextMenu = new ContextMenu(); return l;
        }
        static int DropIndex(ListBox l, double y, out double lineY)
        {
            int at = l.Items.Count; lineY = 0; for (int i = 0; i < l.Items.Count; i++) { ListBoxItem c = l.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem; if (c == null || !c.IsVisible) continue; double top = c.TranslatePoint(new Point(0, 0), l).Y; if (y < top + c.ActualHeight / 2) { lineY = top; return i; } lineY = top + c.ActualHeight; at = i + 1; } return at;
        }
        public void BeginRowDrag(RowView v, ConfigLine line) { ListBox l = lists[Cur]; if (!l.SelectedItems.Contains(line)) l.SelectedItem = line; DragDrop.DoDragDrop(v, new DataObject("aporows", "1"), DragDropEffects.Move); dropLine.Visibility = Visibility.Collapsed; }
        List<ConfigLine> Selected() { return Cur == null ? new List<ConfigLine>() : Cur.Lines.Where(lists[Cur].SelectedItems.Contains).ToList(); }
        void Power(bool on) { foreach (ConfigLine l in Selected()) if (l.Kind != Kind.Text && l.Enabled != on) Cur.Edit(l, l.Compose(on, l.Args), null); }
        public ConfigDoc DocOf(ConfigLine l) { return Cur != null && Cur.Lines.Contains(l) ? Cur : Docs.FirstOrDefault(d => d.Lines.Contains(l)) ?? Cur; }
        bool Copied() { List<ConfigLine> s = Selected(); return s.Count > 0 && CopyText(string.Join("\r\n", s.Select(l => l.Raw))); } void CopyRows() { Copied(); }
        void CutRows() { if (Copied()) DeleteRows(); } // rows only go once they are safely on the clipboard
        void DeleteRows() { if (Cur != null) Cur.Remove(Selected()); }
        string[] ClipLines() { return ClipText().Replace("\r", "").Split('\n').Where(x => x.Trim() != "").ToArray(); }
        void PasteRows() { PasteAfter(null); } void PasteAfter(ConfigLine l) { string[] c = ClipLines(); if (c.Length > 0) AddRows(c, l ?? Selected().LastOrDefault()); }
        void ImportFilters() { string[] c = ClipLines().Where(x => { ConfigLine l = new ConfigLine(x.Trim()); return l.Enabled && (l.Kind == Kind.Preamp || l.Kind == Kind.Filter || l.Kind == Kind.GraphicEQ) && !l.Args.StartsWith("OFF", StringComparison.OrdinalIgnoreCase); }).Select(x => x.Trim()).ToArray(); if (c.Length == 0) Say("Copy an AutoEq or REW filter list first, then choose this again.", true); else { AddRows(c, null); Say("Added " + c.Length + " rows."); } }
        public void AddRows(string[] raws, ConfigLine after)
        {
            if (Cur == null) return; int at = after == null || !Cur.Lines.Contains(after) ? Cur.Lines.Count : Cur.Lines.IndexOf(after) + 1; Cur.Insert(at, raws); ListBox l = lists[Cur]; l.SelectedItems.Clear(); for (int i = 0; i < raws.Length; i++) l.SelectedItems.Add(Cur.Lines[at + i]); l.ScrollIntoView(Cur.Lines[at + raws.Length - 1]);
        }
        public void ShowAddMenu(UIElement at, ConfigLine after)
        {
            ContextMenu c = new ContextMenu(); Func<string, string, MenuItem> a = (h, raw) => Ui.Item(h, () => AddRows(new[] { raw }, after));
            c.Items.Add(Ui.Item("VST plugin…", () => PickPlugin(lib => AddRows(new[] { "VSTPlugin: Library " + VstSpec.Quote(lib) }, after)))); c.Items.Add(a("Preamp (volume)", "Preamp: 0 dB")); c.Items.Add(new Separator());
            MenuItem f = Ui.Sub("Parametric filter"); foreach (string[] t in FilterSpec.Types) { FilterSpec s = new FilterSpec(); s.ChangeType(t[0]); s.Freq = t[0][0] == 'L' && t[0][1] == 'S' ? 100 : t[0] == "HPQ" ? 80 : t[0][0] == 'H' ? 8000 : t[0] == "LPQ" ? 12000 : 1000; f.Items.Add(a(t[1], "Filter: " + s)); } c.Items.Add(f);
            c.Items.Add(Ui.Sub("Graphic equalizer", a("15 bands", "GraphicEQ: " + Bands.Format(Bands.B15.Select(x => new[] { x, 0.0 }))), a("31 bands", "GraphicEQ: " + Bands.Format(Bands.B31.Select(x => new[] { x, 0.0 }))), a("Custom points", "GraphicEQ: 50 0; 200 0; 1000 0; 5000 0; 15000 0"))); c.Items.Add(new Separator());
            MenuItem inc = Ui.Sub("Include another file"); string dir = Cur != null && Cur.Path != null ? System.IO.Path.GetDirectoryName(Cur.Path) : Env.ConfigDir; if (Directory.Exists(dir)) foreach (string p in Directory.GetFiles(dir, "*.txt")) { string n = System.IO.Path.GetFileName(p); if (Cur == null || !n.Equals(Cur.Name, StringComparison.OrdinalIgnoreCase)) inc.Items.Add(a(Ui.Esc(n), "Include: " + n)); } inc.IsEnabled = inc.Items.Count > 0; c.Items.Add(inc);
            c.Items.Add(Ui.Sub("Choose what to process", a("Device", "Device: all"), a("Channel", "Channel: all"), a("Stage", "Stage: post-mix capture"))); c.Items.Add(Ui.Sub("Advanced", a("Delay", "Delay: 10 ms"), a("Copy channels", "Copy: L=L R=R"), a("Convolution (impulse response)", "Convolution: "), a("Loudness correction", "LoudnessCorrection: State 1 ReferenceLevel 75 ReferenceOffset 0 Attenuation 1.0"), Ui.Item("If … EndIf", () => AddRows(new[] { "If: sampleRate == 48000", "EndIf:" }, after)))); c.Items.Add(a("Note", "# New note")); c.Items.Add(new Separator()); c.Items.Add(Ui.Item("Paste rows", () => PasteAfter(after))); Ui.Popup(at, c);
        }

        // ---------- files ----------
        void OpenInitial()
        {
            List<string> want = S.Open.Where(File.Exists).ToList(); string act = S.Active;
            if (want.Count == 0 && !Env.TestConfig) using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\EqualizerAPO\Configuration Editor")) // first run: same tabs as the original editor
                    if (k != null) { string[] o = k.GetValue("openFiles") as string[]; if (o != null) { want = o.Where(File.Exists).ToList(); int ix = k.GetValue("tabIndex") is int ? (int)k.GetValue("tabIndex") : 0; if (ix >= 0 && ix < o.Length) act = o[ix]; } }
            if (want.Count == 0 && File.Exists(Env.MainConfig)) want.Add(Env.MainConfig); foreach (string p in want) Add(p); ConfigDoc a = Docs.FirstOrDefault(d => d.Path.Equals(act, StringComparison.OrdinalIgnoreCase)) ?? Docs.FirstOrDefault(); if (a != null) Select(a); else New();
        }
        ConfigDoc Add(string path)
        {
            ConfigDoc d = Docs.FirstOrDefault(x => x.Path != null && x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); if (d != null) return d;
            try { d = ConfigDoc.Load(path); } catch (IOException ex) { Say(ex.Message, true); return null; } catch (UnauthorizedAccessException ex) { Say(ex.Message, true); return null; } Attach(d); return d;
        }
        void Attach(ConfigDoc d) { Docs.Add(d); d.Edited += () => { if (S.Instant && d.Path != null) { if (!saveT.IsEnabled) saveT.Start(); } if (d == Cur) UndoState(); Recalc(); }; d.StateChanged += Tabs; }
        public void OpenFile(string path) { ConfigDoc d = Add(System.IO.Path.GetFullPath(path)); if (d != null) { Select(d); Go(0); } }
        public void Select(ConfigDoc d) { Cur = d; ListBox l; if (!lists.TryGetValue(d, out l)) lists[d] = l = ListFor(d); listHost.Content = l; Tabs(); UndoState(); Recalc(); }
        void UndoState() { undoB.IsEnabled = Cur != null && Cur.CanUndo; redoB.IsEnabled = Cur != null && Cur.CanRedo; }
        void Tabs()
        {
            tabs.Children.Clear(); foreach (ConfigDoc x in Docs)
            {
                ConfigDoc d = x; Tgl t = new Tgl(); t.SetResourceReference(StyleProperty, "PageTab"); t.IsChecked = d == Cur; t.Padding = new Thickness(11, 4, 5, 4); Button c = Ui.Icon("\uE8BB", "Close " + d.Name, () => CloseDoc(d), 8); c.MinHeight = 20; c.Padding = new Thickness(5, 3, 5, 3); c.Margin(5, 0, 0, 0); t.Content = Ui.H(Ui.Text(d.Name + (d.Dirty ? " •" : "")), c); t.Named(d.Name); t.Toggled += delegate { Select(d); }; t.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) CloseDoc(d); }; t.Menu(m => DocMenu(m, d)); tabs.Children.Add(t); if (d == Cur) Dispatcher.BeginInvoke((Action)t.BringIntoView, DispatcherPriority.Background);
            }
        }
        void New() { ConfigDoc d = new ConfigDoc(); d.FinalNewLine = true; Attach(d); Select(d); if (Ready) Go(0); }
        void OpenDialog() { OpenFileDialog f = new OpenFileDialog(); f.InitialDirectory = Env.ConfigDir; f.Filter = "Config files|*.txt|All files|*.*"; f.Multiselect = true; if (f.ShowDialog(this) == true) foreach (string p in f.FileNames) OpenFile(p); }
        public bool Save(ConfigDoc d)
        {
            if (d == null) return false; if (d.Path == null) return SaveAs(d);
            try
            {
                if (File.Exists(d.Path) && File.GetLastWriteTimeUtc(d.Path) != d.DiskTime)
                {
                    Encoding enc; string disk = ConfigDoc.ReadText(d.Path, out enc);
                    if (!d.SameAs(disk)) { if (ToolsFile.Ours(d.Path)) { d.Reload(); Say(d.Name + " is written by the Audio tab, so change it there.", true); return true; } if (asking) return false; asking = true; if (Ready && !IsVisible) Reveal(); MessageBoxResult r; try { r = MessageBox.Show(this, d.Name + " was changed by another program.\n\nYes: keep your version from this window.\nNo: load the version on disk.", "File changed", MessageBoxButton.YesNo, MessageBoxImage.Warning); } finally { asking = false; } if (r == MessageBoxResult.No) { d.Reload(); return true; } }
                }
                d.Save(d.Path); if (!S.Instant) Say("Saved " + d.Name); Remeasure(); return true;
            }
            catch (IOException ex) { Say("Not saved: " + ex.Message, true); } catch (UnauthorizedAccessException) { Say("Not saved: Windows denied access to " + d.Name, true); } return false;
        }
        bool SaveAs(ConfigDoc d) { if (d == null) return false; SaveFileDialog f = new SaveFileDialog(); f.InitialDirectory = d.Path == null ? Env.ConfigDir : System.IO.Path.GetDirectoryName(d.Path); f.FileName = d.Name; f.Filter = "Config files|*.txt"; if (f.ShowDialog(this) != true) return false; if (Docs.Any(x => x != d && x.Path != null && x.Path.Equals(f.FileName, StringComparison.OrdinalIgnoreCase))) { Say(System.IO.Path.GetFileName(f.FileName) + " is already open in another tab. Close that tab first or pick another name.", true); return false; } try { d.Save(f.FileName); Say("Saved " + d.Name); Remeasure(); return true; } catch (IOException ex) { Say("Not saved: " + ex.Message, true); } catch (UnauthorizedAccessException ex) { Say("Not saved: " + ex.Message, true); } return false; }
        void AutoSave() { foreach (ConfigDoc d in Docs.Where(x => x.Dirty && x.Path != null).ToList()) if (S.Instant) Save(d); }
        public void CheckDisk() { foreach (ConfigDoc d in Docs.Where(x => !x.Dirty && x.Path != null && File.Exists(x.Path)).ToList()) if (File.GetLastWriteTimeUtc(d.Path) != d.DiskTime) try { Encoding e; if (!d.SameAs(ConfigDoc.ReadText(d.Path, out e))) { d.Reload(); Say(d.Name + " was updated by another program."); } else d.DiskTime = File.GetLastWriteTimeUtc(d.Path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        bool Confirm(ConfigDoc d) { if (!d.Dirty || (d.Path == null && d.Lines.Count == 0)) return true; MessageBoxResult r = MessageBox.Show(this, "Save changes to " + d.Name + "?", "APO Studio", MessageBoxButton.YesNoCancel, MessageBoxImage.Question); return r == MessageBoxResult.No || (r == MessageBoxResult.Yes && Save(d)); }
        void CloseDoc(ConfigDoc d) { if (d.Lines.Any(vst.ContainsKey)) { Say("Close the plugin window from " + d.Name + " first.", true); return; } if (d == Cur) Commit(); if (!Docs.Contains(d) || !Confirm(d)) return; int i = Docs.IndexOf(d); Docs.Remove(d); lists.Remove(d); if (Docs.Count == 0) New(); else if (d == Cur) Select(Docs[Math.Min(i, Docs.Count - 1)]); else Tabs(); }
        void OnClosing(object o, System.ComponentModel.CancelEventArgs e)
        {
            Commit(); if (AudioP != null) AudioP.Flush(); saveT.Stop(); AutoSave(); if (S.Tray && !Leaving) { e.Cancel = true; ToTray(); return; } foreach (ConfigDoc d in Docs.ToList()) if (!Confirm(d)) { e.Cancel = true; Leaving = false; return; } if (Remote != null) Remote.Dispose(); CloseSheet(); Play.End(); AudioTab().Flush(); if (mini != null) MiniToggle(); BoardTab().EndMore(); AudioTab().EndCheck(); Hot.Dispose(); Fps.Dispose(); Mix.Dispose(); Vm.Close();
            foreach (Process p in vst.Values.ToList()) try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            Remember(); FlushSettings();
        }
        void Remember()
        {
            S.Open = Docs.Where(d => d.Path != null).Select(d => d.Path).ToList(); S.Active = Cur == null || Cur.Path == null ? "" : Cur.Path; S.Maximized = WindowState == WindowState.Maximized || (WindowState == WindowState.Minimized && wasMax); Rect b = RestoreBounds; if (!b.IsEmpty) { S.W = b.Width; S.H = b.Height; } if (S.ShowAnalysis) S.AnalysisH = eq.RowDefinitions[3].Height.Value;
        }
        /// Sliders call this many times a second, so the file is written once things settle.
        public void SaveSettings() { setT.Stop(); setT.Start(); }
        public void FlushSettings() { setT.Stop(); try { S.Save(); } catch (IOException ex) { Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { Say(ex.Message, true); } }
        public string Relative(string file, ConfigDoc d) { string dir = System.IO.Path.GetDirectoryName(d.Path ?? Env.MainConfig) + "\\"; return file.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ? file.Substring(dir.Length) : file; }
        void Keys(object o, KeyEventArgs e)
        {
            if (Quick.Capture != null) { e.Handled = true; Quick.Capture(e); return; }
            if (sheet != null) { if (e.Key == Key.Escape) { e.Handled = true; CloseSheet(); } return; }
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control, text = Keyboard.FocusedElement is TextBox; Action a = null;
            if (ctrl) switch (e.Key) { case Key.S: Commit(); a = () => Save(Cur); break; case Key.N: a = New; break; case Key.O: a = OpenDialog; break; case Key.D1: case Key.D2: case Key.D3: case Key.D4: case Key.D5: a = () => Go(PageAt(e.Key - Key.D1)); break; case Key.F: a = () => { Go(2); SettingsP.FocusSearch(); }; break; }
            if (a == null && !text && page.Content == eq && Cur != null) { if (ctrl) switch (e.Key) { case Key.Z: a = Cur.Undo; break; case Key.Y: a = Cur.Redo; break; case Key.X: a = CutRows; break; case Key.C: a = CopyRows; break; case Key.V: a = PasteRows; break; } else if (e.Key == Key.Delete) a = DeleteRows; }
            if (a != null) { e.Handled = true; a(); }
        }
        /// Text boxes commit on focus loss; make sure Ctrl+S includes what is being typed.
        static void Commit() { TextBox t = Keyboard.FocusedElement as TextBox; if (t != null) { Keyboard.ClearFocus(); t.Focus(); } }
        async void FilesDropped(object o, DragEventArgs e)
        {
            string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f == null) return; e.Handled = true; List<string> plug = new List<string>(); // sounds go to the soundboard when it is open; mp3 and friends can't be anything else
            string[] snd = f.Where(p => BoardPage.IsSound(p) && (page.Content == boardP && boardP != null || !".wav.flac.ogg".Contains(System.IO.Path.GetExtension(p).ToLowerInvariant()))).ToArray(); if (snd.Length > 0) { Go(3); BoardTab().AddFiles(snd); f = f.Except(snd).ToArray(); }
            string pack = f.FirstOrDefault(x => x.EndsWith(Pack.Ext, StringComparison.OrdinalIgnoreCase)); if (pack != null) OpenPack(pack);
            foreach (string p in f) switch (System.IO.Path.GetExtension(p).ToLowerInvariant()) { case ".txt": OpenFile(p); break; case ".gif": case ".png": case ".jpg": case ".jpeg": case ".bmp": S.Theme.Image = p; if (S.Theme.Opacity > 0.85) S.Theme.Opacity = 0.7; ApplyTheme(); SaveSettings(); if (SettingsP != null) SettingsP.Rebuild(); break; case ".dll": case ".zip": plug.Add(p); break; case ".wav": case ".flac": case ".ogg": Go(0); AddRows(new[] { "Convolution: " + Relative(p, Cur) }, null); break; }
            if (plug.Count > 0) await InstallFrom(plug);
        }
        public async Task InstallFrom(IEnumerable<string> sources)
        {
            string st = Plugins.NewStaging(); try { Say("Checking plugins…"); await Task.Run(() => { foreach (string s in sources) Plugins.Collect(s, st); }); Say(await Task.Run(() => Plugins.Install(st))); } catch (IOException ex) { Say(ex.Message, true); } catch (InvalidDataException) { Say("That zip file is damaged.", true); } catch (UnauthorizedAccessException ex) { Say(ex.Message, true); }
            finally { Plugins.Discard(st); } if (SettingsP != null) SettingsP.Rebuild();
        }

        // ---------- plugins ----------
        public void PickPlugin(Action<string> use) { PluginPicker p = new PluginPicker(this); if (p.ShowDialog() == true) use(p.Chosen); }
        public async void OpenVst(ConfigDoc d, ConfigLine l)
        {
            if (vst.ContainsKey(l)) { Say("That plugin window is already open."); return; } VstSpec v = VstSpec.Parse(l.Args); if (v == null) return;
            ProcessStartInfo si = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--vst \"" + v.FullPath + "\" " + (S.VstLive ? "1" : "0")); si.UseShellExecute = false; si.RedirectStandardInput = si.RedirectStandardOutput = true; si.StandardOutputEncoding = Encoding.UTF8; string lib = v.Library, err = null;
            Process started; try { started = Process.Start(si); } catch (System.ComponentModel.Win32Exception ex) { Say("The plugin window could not open: " + ex.Message, true); return; }
            using (Process p = started)
            {
                vst[l] = p; try
                {
                    byte[] b = Encoding.UTF8.GetBytes(v.Rest); await p.StandardInput.BaseStream.WriteAsync(b, 0, b.Length); p.StandardInput.Close(); string s;
                    while ((s = await p.StandardOutput.ReadLineAsync()) != null)
                    {
                        if (s.StartsWith("ERR ")) { err = s.Substring(4); continue; } if (!s.StartsWith("SET ") || !d.Lines.Contains(l)) continue; VstSpec now = VstSpec.Parse(l.Args); if (now == null || now.Library != lib) continue; now.Rest = s.Substring(4); d.Edit(l, l.Compose(l.Enabled, now.ToString()), null);
                    }
                    await Task.Run(() => p.WaitForExit()); if (err != null) Say(Num.FileName(lib) + ": " + err, true); else if (p.ExitCode != 0) Say(Num.FileName(lib) + " crashed. Your last settings are kept.", true);
                }
                catch (IOException) { Say(Num.FileName(lib) + " closed unexpectedly.", true); } finally { vst.Remove(l); }
            }
        }

        // ---------- analysis ----------
        public void Recalc() { if (!S.ShowAnalysis || chanBox == null) return; calcT.Stop(); calcT.Start(); }
        async void Calc()
        {
            int gen = ++calcGen; Dictionary<string, string[]> open = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase); foreach (ConfigDoc d in Docs) if (d.Path != null) open[d.Path] = d.Lines.Select(l => l.Raw).ToArray();
            string start = S.StartFromCurrent && Cur != null ? Cur.Path ?? "untitled" : Env.MainConfig; if (Cur != null && Cur.Path == null) open["untitled"] = Cur.Lines.Select(l => l.Raw).ToArray(); string[] ch = ChannelNames(); string c = S.Channel, dv = Dev == null ? "" : Dev.Pattern; bool inp = Dev != null && Dev.Input; double rate = Dev == null || Dev.Rate == 0 ? 48000 : Dev.Rate;
            Curve r = await Task.Run(() => new Analyzer(rate, ch, dv, p => { string[] x; if (open.TryGetValue(System.IO.Path.IsPathRooted(p) ? System.IO.Path.GetFullPath(p) : p, out x)) return x; Encoding e; return ConfigDoc.ReadText(p, out e).Replace("\r", "").Split('\n'); }) { Input = inp }.Run(start, c));
            if (gen != calcGen) return; graph.Data = r; graph.Handles = Cur == null ? new List<ResponseGraph.Handle>() : Cur.Lines.Where(l => l.Kind == Kind.Filter && l.Enabled).Select(l => new ResponseGraph.Handle { Line = l, Spec = FilterSpec.TryParse(l.Args) }).Where(h => h.Spec != null).Take(60).ToList(); if (!CanMeasure) graph.Measured = null; graph.Refresh(); Stats();
        }
        bool CanMeasure { get { return S.Measure && !S.StartFromCurrent && !Env.TestConfig && Env.Installed && (Dev == null || !Dev.Input); } } // the benchmark tool only plays, so for a mic it would show the wrong rows
        void Stats()
        {
            Curve m = graph.Measured ?? graph.Data; if (m == null) return; peak.Text = Num.F(m.Peak, 1) + " dB"; peak.Res(TextBlock.ForegroundProperty, m.Peak > 0.05 ? "Warn" : "Text"); peak.ToolTip = m.Peak > 0.05 ? "Above 0 dB: loud audio can clip" : null; lat.Text = m.Latency ?? "–"; init.Text = m.Init ?? "–"; cpu.Text = m.Cpu ?? "–";
            note.Text = m.Measured ? "" : m.Note == "" ? "" : "Not in this graph: " + m.Note;
        }
        public void Remeasure() { if (chanBox == null || !S.ShowAnalysis) return; if (!CanMeasure) { graph.Measured = null; graph.Refresh(); Stats(); return; } measT.Stop(); measT.Start(); }
        bool missed; // something changed while the window was hidden
        async void RunMeasure()
        {
            if (measuring) { measT.Start(); return; } if (!CanMeasure) return; if (!IsVisible) { missed = true; return; } measuring = true; AudioDevice d = Dev; int n = ChannelNames().Length, i = Math.Max(0, chanBox.SelectedIndex);
            try { Curve c = await Task.Run(() => ApoStudio.Measure.Run(d, n, i)); if (CanMeasure) { graph.Measured = c; graph.Refresh(); Stats(); } }
            catch (Exception ex) { graph.Measured = null; graph.Refresh(); Stats(); note.Text = "Could not measure with plugins: " + ex.Message; } finally { measuring = false; }
        }
    }

    /// Searchable list of everything in APO's VSTPlugins folder.
    public class PluginPicker : Window
    {
        public string Chosen; static List<string> cache; static string cacheOf; readonly ListBox list = new ListBox(); readonly TextBox find = new TextBox(); readonly TextBlock count = Ui.Text("Reading your plugins…", "Muted");
        public PluginPicker(MainWindow w)
        {
            Owner = w; Title = "Choose a plugin"; Width = 520; Height = 600; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; this.Res(BackgroundProperty, "Bg").Res(ForegroundProperty, "Text").Res(FontFamilyProperty, "Font"); SourceInitialized += delegate { Theming.TitleBar(this, w.S.Theme); };
            DockPanel d = new DockPanel(); d.Margin = new Thickness(14); find.Named("Search plugins"); find.MinHeight = 32; find.FontSize = 14; find.TextChanged += delegate { Filter(); }; DockPanel.SetDock(find, Dock.Top); d.Children.Add(find); count.Margin(2, 6, 0, 6); DockPanel.SetDock(count, Dock.Top); d.Children.Add(count);
            DockPanel b = new DockPanel(); b.Margin(0, 10, 0, 0); Button ok = Ui.Btn("Use plugin", Use, "Primary"); DockPanel.SetDock(ok, Dock.Right); b.Children.Add(ok); b.Children.Add(Ui.H(Ui.Btn("Get more plugins", () => { DialogResult = false; w.Go(2); w.SettingsP.Show("Plugins"); }), Ui.Btn("Browse…", () => { OpenFileDialog f = new OpenFileDialog(); f.Filter = "VST2 plugins|*.dll"; if (Directory.Exists(Env.PluginDir)) f.InitialDirectory = Env.PluginDir; if (f.ShowDialog(this) != true) return; if (!Plugins.IsVst2x64(f.FileName)) { count.Text = "That file is not a 64-bit VST2 plugin."; return; } string dir = Env.PluginDir + "\\"; Chosen = f.FileName.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ? f.FileName.Substring(dir.Length) : f.FileName; DialogResult = true; }).Margin(8, 0, 0, 0))); DockPanel.SetDock(b, Dock.Bottom); d.Children.Add(b);
            list.SetResourceReference(StyleProperty, "Plain"); list.Named("Plugins"); list.MouseDoubleClick += (o, e) => { if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) != null) Use(); }; Border bd = new Border(); bd.Child = list; bd.BorderThickness = new Thickness(1); bd.Res(Border.BorderBrushProperty, "Line").Res(Border.BackgroundProperty, "Solid"); d.Children.Add(bd); Content = d;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) DialogResult = false; else if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button)) { Use(); e.Handled = true; } else if (e.Key == Key.Down && find.IsKeyboardFocused && list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); list.ScrollIntoView(list.SelectedItem); e.Handled = true; } }; Loaded += async delegate { find.Focus(); await Scan(); Filter(); };
        }
        static async Task Scan()
        {
            string dir = Env.PluginDir; if (!Directory.Exists(dir)) { cache = new List<string>(); return; } // a folder only changes its own time, so every subfolder counts
            string now = await Task.Run(() => dir + string.Concat(new[] { dir }.Concat(Directory.GetDirectories(dir, "*", SearchOption.AllDirectories)).Select(x => "|" + x + Directory.GetLastWriteTimeUtc(x).Ticks))); if (cache != null && now == cacheOf) return;
            cache = await Task.Run(() => Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories).AsParallel().Where(Plugins.IsVst2x64).Select(p => p.Substring(dir.Length + 1)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()); cacheOf = now;
        }
        void Filter() { if (cache == null) return; string[] q = find.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); List<string> r = cache.Where(p => q.All(x => p.ToLowerInvariant().Contains(x))).ToList(); list.ItemsSource = r; if (r.Count > 0) list.SelectedIndex = 0; count.Text = cache.Count == 0 ? "No plugins installed yet." : r.Count == 0 ? "No match." : r.Count + (r.Count == 1 ? " plugin" : " plugins"); }
        void Use() { if (list.SelectedItem == null) return; Chosen = (string)list.SelectedItem; DialogResult = true; }
    }
}
