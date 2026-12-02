// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Servo.Embedding;
using ServoBrowser.WinUI.Controls;
using ServoBrowser.WinUI.Models;
using ServoBrowser.WinUI.Services;
using Windows.Foundation;
using Windows.System;
using WinRT.Interop;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace ServoBrowser.WinUI
{
    public sealed partial class MainWindow : Window
    {
        private const string HomeUrl = "servo://newtab";

        private readonly nint _hwnd;
        private readonly DispatcherQueue _dispatcher;
        private readonly DispatcherQueueTimer _animTimer;
        private readonly Dictionary<TabViewItem, ServoViewportHost> _tabs = new();
        private readonly BrowserDataService _dataService = new();

        private ServoViewportHost? _activeHost;
        private int _activeFindId = -1;
        private bool _modalOpen;
        private bool _updatingSettingsUi;
        private int _animatingTabs;

        public MainWindow()
        {
            InitializeComponent();

            _hwnd = WindowNative.GetWindowHandle(this);
            _dispatcher = DispatcherQueue.GetForCurrentThread();

            Title = "Servo Browser";
            string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app_logo.ico");
            if (System.IO.File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(TitleBarDragRegion);

            _animTimer = _dispatcher.CreateTimer();
            _animTimer.Interval = TimeSpan.FromMilliseconds(16);
            _animTimer.Tick += (_, _) => App.SpinEventLoopOnce();

            RootGrid.PreviewKeyDown += OnRootKeyDown;
            RootGrid.PreviewKeyUp += OnRootKeyUp;
            RootGrid.CharacterReceived += OnRootCharacterReceived;
            ViewportPlaceholder.Loaded += (_, _) => UpdateViewportBounds();
            AppWindow.Changed += OnAppWindowChanged;
            Closed += OnWindowClosed;

            CreateNewTab(HomeUrl);
        }

        private void CreateNewTab(string url, nint newWebViewRequest = default, bool isPrivate = false)
        {
            bool isInternal = url.StartsWith("servo://", StringComparison.OrdinalIgnoreCase);
            string initialTitle = isInternal ? GetInternalPageTitle(url) : (isPrivate ? "Private Tab" : "New Tab");
            var session = new TabSession
            {
                Url = url,
                Title = initialTitle,
                IsPrivate = isPrivate,
            };
            var tabItem = new TabViewItem
            {
                Header = session.Title,
                IconSource = new FontIconSource { Glyph = isInternal ? "\uE713" : (isPrivate ? "\uE72E" : "\uE774") },
                Tag = session,
            };

            float scale = (float)(ViewportPlaceholder.XamlRoot?.RasterizationScale ?? 1.0);
            string engineUrl = isInternal ? "about:blank" : url;
            var host = new ServoViewportHost(_hwnd, _dispatcher, session, engineUrl, scale, newWebViewRequest);

            host.TitleChanged += (s, title) =>
            {
                if (s.IsInternalPage) return;
                string label = string.IsNullOrWhiteSpace(title) ? (s.IsPrivate ? "Private Tab" : "New Tab") : title;
                tabItem.Header = s.IsPrivate ? $"[Private] {label}" : label;
                SyncVerticalTabsList();
                if (host == _activeHost)
                {
                    Title = $"{tabItem.Header} - Servo Browser";
                }
            };

            host.UrlChanged += (s, newUrl) =>
            {
                if (s.IsInternalPage && string.Equals(newUrl, "about:blank", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                if (!s.IsPrivate)
                {
                    _dataService.RecordHistory(newUrl, s.Title);
                }
                if (host == _activeHost)
                {
                    if (Omnibox.FocusState == FocusState.Unfocused) Omnibox.Text = newUrl;
                    UpdateSecurityIcon(s);
                }
                UpdateBookmarkIcon();
            };

            host.StatusTextChanged += (_, text) =>
            {
                if (host == _activeHost)
                {
                    StatusTextBlock.Text = text ?? string.Empty;
                }
            };

            host.LoadStatusChanged += (s, status) =>
            {
                if (host == _activeHost)
                {
                    UpdateToolbarFromSession(s);
                }
            };

            host.ViewportClicked += OnViewportClicked;

            host.AnimatingChanged += (_, animating) =>
            {
                _animatingTabs = Math.Max(0, _animatingTabs + (animating ? 1 : -1));
                if (_animatingTabs > 0 && !_animTimer.IsRunning)
                {
                    _animTimer.Start();
                }
                else if (_animatingTabs == 0 && _animTimer.IsRunning)
                {
                    _animTimer.Stop();
                }
            };

            host.FindResultReceived += (_, identifier, count) =>
            {
                _activeFindId = identifier;
                FindCountLabel.Text = count > 0 ? $"{count} matches" : "0 matches";
            };

            host.AlertRequested += async (_, message) =>
            {
                await ShowAlertAsync(message);
            };

            host.PermissionRequested += async (origin, permissionType, respond) =>
            {
                bool granted = await ShowPermissionPromptAsync(origin, permissionType);
                respond(granted);
            };

            host.ZoomDeltaRequested += delta =>
            {
                if (host == _activeHost)
                {
                    SetActiveZoom(host.GetZoom() + delta);
                }
            };

            host.NewTabRequested += request =>
            {
                CreateNewTab(string.Empty, request);
            };

            _tabs[tabItem] = host;
            BrowserTabView.TabItems.Add(tabItem);
            BrowserTabView.SelectedItem = tabItem;
            SyncVerticalTabsList();
        }

        private async System.Threading.Tasks.Task ShowAlertAsync(string message)
        {
            if (_modalOpen || RootGrid.XamlRoot == null) return;
            _modalOpen = true;
            UpdateViewportBounds();
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "Page message",
                    Content = message,
                    CloseButtonText = "OK",
                    XamlRoot = RootGrid.XamlRoot,
                };
                await dialog.ShowAsync();
            }
            finally
            {
                _modalOpen = false;
                UpdateViewportBounds();
            }
        }

        private async System.Threading.Tasks.Task<bool> ShowPermissionPromptAsync(string origin, int permissionType)
        {
            if (_modalOpen || RootGrid.XamlRoot == null) return false;
            string label = permissionType switch
            {
                0 => "your location",
                1 => "notifications",
                3 => "MIDI devices",
                4 => "your camera",
                5 => "your microphone",
                9 => "Bluetooth devices",
                10 => "persistent storage",
                _ => $"permission #{permissionType}",
            };
            string site = string.IsNullOrWhiteSpace(origin) ? (_activeHost?.Session.Url ?? "This site") : origin;

            _modalOpen = true;
            UpdateViewportBounds();
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "Permission request",
                    Content = $"{site} wants to access {label}.",
                    PrimaryButtonText = "Allow",
                    CloseButtonText = "Block",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = RootGrid.XamlRoot,
                };
                var result = await dialog.ShowAsync();
                return result == ContentDialogResult.Primary;
            }
            catch
            {
                return false;
            }
            finally
            {
                _modalOpen = false;
                UpdateViewportBounds();
            }
        }

        private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (BrowserTabView.SelectedItem is TabViewItem selected && _tabs.TryGetValue(selected, out var host))
            {
                _activeHost = host;
                Omnibox.Text = host.Session.Url;
                Title = $"{host.Session.Title} - Servo Browser";
                UpdateToolbarFromSession(host.Session);
                UpdateBookmarkIcon();
                UpdateViewportBounds();
            }
        }

        private void OnAddTabButtonClick(TabView sender, object args) => CreateNewTab(HomeUrl);

        private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
        {
            CloseTabItem(args.Tab);
        }

        private void CloseTabItem(TabViewItem tab)
        {
            int idx = BrowserTabView.TabItems.IndexOf(tab);
            if (_tabs.TryGetValue(tab, out var host))
            {
                _tabs.Remove(tab);
                if (_activeHost == host)
                {
                    _activeHost = null;
                }
                host.Dispose();
            }

            BrowserTabView.TabItems.Remove(tab);
            if (BrowserTabView.TabItems.Count == 0)
            {
                Close();
                return;
            }

            if (BrowserTabView.SelectedItem == null && BrowserTabView.TabItems.Count > 0)
            {
                int nextIdx = Math.Clamp(idx, 0, BrowserTabView.TabItems.Count - 1);
                BrowserTabView.SelectedIndex = nextIdx;
            }
            if (BrowserTabView.SelectedItem is TabViewItem selected && _tabs.TryGetValue(selected, out var nextHost))
            {
                _activeHost = nextHost;
                Omnibox.Text = nextHost.Session.Url;
                Title = $"{nextHost.Session.Title} - Servo Browser";
                UpdateToolbarFromSession(nextHost.Session);
                UpdateBookmarkIcon();
            }
            SyncVerticalTabsList();
            UpdateViewportBounds();
        }

        private void UpdateToolbarFromSession(TabSession session)
        {
            BackButton.IsEnabled = !session.IsInternalPage && session.CanGoBack;
            ForwardButton.IsEnabled = !session.IsInternalPage && session.CanGoForward;
            ReloadIcon.Glyph = session.IsLoading ? "\uE711" : "\uE72C";
            LoadProgressBar.Visibility = session.IsLoading ? Visibility.Visible : Visibility.Collapsed;
            PrivateBadge.Visibility = session.IsPrivate ? Visibility.Visible : Visibility.Collapsed;
            Omnibox.PlaceholderText = session.IsPrivate ? "Private search, URL, or > for commands" : "Search, enter URL, or type > for commands";
            UpdateSecurityIcon(session);
        }

        private void UpdateSecurityIcon(TabSession session)
        {
            if (session.IsInternalPage)
            {
                SecurityIcon.Glyph = "\uE713";
                SecurityFlyoutIcon.Glyph = "\uE713";
                SecurityTitleText.Text = "Servo Browser page";
                SecurityDescText.Text = "You're viewing a built-in Servo Browser page.";
                SecurityHostText.Text = session.Url;
                SecurityModeText.Text = session.IsPrivate ? "Private Tab" : "Standard Tab";
                return;
            }

            bool isHttps = session.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            SecurityIcon.Glyph = isHttps ? "\uE72E" : "\uE774";
            SecurityFlyoutIcon.Glyph = SecurityIcon.Glyph;
            SecurityTitleText.Text = isHttps ? "Connection is secure" : "Connection is not secure";
            SecurityDescText.Text = isHttps
                ? "Your information (passwords, messages, cookies) is encrypted with TLS when sent to this site."
                : "This site does not use HTTPS encryption. Avoid entering sensitive information.";

            string hostLabel = session.Url;
            if (Uri.TryCreate(session.Url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
            {
                hostLabel = $"{uri.Host} ({uri.Scheme.ToUpperInvariant()})";
            }
            SecurityHostText.Text = $"Site: {hostLabel}";
            SecurityModeText.Text = session.IsPrivate
                ? "Mode: Private Tab (isolated cookies, no history saved)"
                : "Mode: Standard Tab (persistent cookies & history)";
        }

        private void OnSecurityButtonClick(object sender, RoutedEventArgs e)
        {
            if (_activeHost != null)
            {
                UpdateSecurityIcon(_activeHost.Session);
            }
        }

        private void OnSecurityOpenSettingsClick(object sender, RoutedEventArgs e)
        {
            SecurityFlyout.Hide();
            OpenInternalPage("servo://settings");
        }

        private void SyncVerticalTabsList()
        {
            if (VerticalTabsPanel.Visibility != Visibility.Visible) return;
            VerticalTabsList.Items.Clear();
            foreach (var item in BrowserTabView.TabItems.OfType<TabViewItem>())
            {
                VerticalTabsList.Items.Add(item.Header?.ToString() ?? "New Tab");
            }
            if (BrowserTabView.SelectedIndex >= 0 && BrowserTabView.SelectedIndex < VerticalTabsList.Items.Count)
            {
                VerticalTabsList.SelectedIndex = BrowserTabView.SelectedIndex;
            }
        }

        private void OnToggleVerticalTabsClick(object sender, RoutedEventArgs e)
        {
            bool showVertical = VerticalTabsPanel.Visibility == Visibility.Collapsed;
            VerticalTabsPanel.Visibility = showVertical ? Visibility.Visible : Visibility.Collapsed;
            BrowserTabView.Visibility = showVertical ? Visibility.Collapsed : Visibility.Visible;
            VerticalTabsTitleBar.Visibility = showVertical ? Visibility.Visible : Visibility.Collapsed;
            SetTitleBar(showVertical ? VerticalTabsTitleBar : TitleBarDragRegion);
            SyncVerticalTabsList();
            UpdateViewportBounds();
        }

        private void OnVerticalTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (VerticalTabsList.SelectedIndex >= 0 && VerticalTabsList.SelectedIndex < BrowserTabView.TabItems.Count)
            {
                BrowserTabView.SelectedIndex = VerticalTabsList.SelectedIndex;
            }
        }

        private void UpdateBookmarkIcon()
        {
            bool bookmarked = _activeHost != null && _dataService.IsBookmarked(_activeHost.Session.Url);
            BookmarkIcon.Glyph = bookmarked ? "\uE735" : "\uE734";
        }

        private void UpdateViewportBounds()
        {
            if (ViewportPlaceholder.XamlRoot == null)
            {
                return;
            }

            bool minimized = AppWindow.Presenter is OverlappedPresenter op &&
                             op.State == OverlappedPresenterState.Minimized;

            double scale = ViewportPlaceholder.XamlRoot.RasterizationScale;
            var transform = ViewportPlaceholder.TransformToVisual(RootGrid);
            Point topLeft = transform.TransformPoint(new Point(0, 0));

            var screenPt = new POINT
            {
                X = (int)Math.Round(topLeft.X * scale),
                Y = (int)Math.Round(topLeft.Y * scale),
            };
            ClientToScreen(_hwnd, ref screenPt);

            int w = Math.Max(1, (int)Math.Round(ViewportPlaceholder.ActualWidth * scale));
            int h = Math.Max(1, (int)Math.Round(ViewportPlaceholder.ActualHeight * scale));

            bool isInternal = _activeHost?.Session.IsInternalPage == true;
            UpdateInternalPageVisibility();

            foreach (var kvp in _tabs)
            {
                bool isVisible = !minimized && !_modalOpen && !isInternal && kvp.Value == _activeHost;
                kvp.Value.SetBounds(screenPt.X, screenPt.Y, w, h, (float)scale, isVisible);
            }
        }

        private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange || args.DidVisibilityChange)
            {
                UpdateViewportBounds();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);

        private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e) => UpdateViewportBounds();

        // Normalize URLs and percent-encode search queries (GEMINI.md invariant #2).
        public static string NormalizeOmniboxInput(string rawInput)
        {
            string trimmed = rawInput.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return HomeUrl;
            }

            if (trimmed.Contains("://", StringComparison.Ordinal) ||
                trimmed.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            if (!trimmed.Contains(' ') && trimmed.Contains('.'))
            {
                return "https://" + trimmed;
            }

            return "https://duckduckgo.com/html/?q=" + Uri.EscapeDataString(trimmed);
        }

        private static readonly (string Label, string CommandKey)[] MasterCommands =
        {
            ("> New Tab (Ctrl+T)", "new_tab"),
            ("> New Private Tab (Ctrl+Shift+N)", "private_tab"),
            ("> Bookmarks (Ctrl+Shift+O)", "bookmarks"),
            ("> History (Ctrl+H)", "history"),
            ("> Settings", "settings"),
            ("> Toggle Vertical Tabs", "vertical_tabs"),
            ("> Switch to Dark Mode", "dark_mode"),
            ("> Switch to Light Mode", "light_mode"),
            ("> Find in Page (Ctrl+F)", "find"),
            ("> Reload Page (Ctrl+R)", "reload"),
            ("> Go Back (Alt+Left)", "back"),
            ("> Go Forward (Alt+Right)", "forward"),
            ("> Zoom In (Ctrl++)", "zoom_in"),
            ("> Zoom Out (Ctrl+-)", "zoom_out"),
            ("> Reset Zoom 100% (Ctrl+0)", "zoom_reset"),
            ("> Print Page (Ctrl+P)", "print"),
            ("> View Page Source (Ctrl+U)", "source"),
            ("> Dump Diagnostics (Ctrl+Shift+D)", "diagnostics"),
            ("> Clear Browsing History", "clear_history"),
            ("> Close Tab (Ctrl+W)", "close_tab"),
        };

        private void OnOmniboxQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            if (args.ChosenSuggestion is BrowserDataService.OmniboxSuggestion suggestion)
            {
                if (suggestion.IsCommand)
                {
                    ExecuteMasterCommand(suggestion.ActionValue);
                    Omnibox.Text = _activeHost?.Session.Url ?? string.Empty;
                    return;
                }
                NavigateActiveTab(suggestion.ActionValue);
                return;
            }

            string query = (args.QueryText ?? string.Empty).Trim();
            if (query.StartsWith(">", StringComparison.Ordinal))
            {
                string term = query.Substring(1).Trim();
                var match = MasterCommands.FirstOrDefault(c => c.Label.Contains(term, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(match.CommandKey))
                {
                    ExecuteMasterCommand(match.CommandKey);
                    Omnibox.Text = _activeHost?.Session.Url ?? string.Empty;
                    return;
                }
            }
            NavigateActiveTab(query);
        }

        private void ExecuteMasterCommand(string cmd)
        {
            switch (cmd)
            {
                case "new_tab": CreateNewTab(HomeUrl); break;
                case "private_tab": CreateNewTab(HomeUrl, isPrivate: true); break;
                case "bookmarks": OpenInternalPage("servo://bookmarks"); break;
                case "history": OpenInternalPage("servo://history"); break;
                case "settings": OpenInternalPage("servo://settings"); break;
                case "vertical_tabs": OnToggleVerticalTabsClick(this, new RoutedEventArgs()); break;
                case "dark_mode":
                    RootGrid.RequestedTheme = ElementTheme.Dark;
                    foreach (var h in _tabs.Values) h.NotifyTheme(true);
                    break;
                case "light_mode":
                    RootGrid.RequestedTheme = ElementTheme.Light;
                    foreach (var h in _tabs.Values) h.NotifyTheme(false);
                    break;
                case "find": OnToggleFindClick(this, new RoutedEventArgs()); break;
                case "reload": _activeHost?.Reload(); break;
                case "back": _activeHost?.GoBack(); break;
                case "forward": _activeHost?.GoForward(); break;
                case "zoom_in": if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() + 0.1f); break;
                case "zoom_out": if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() - 0.1f); break;
                case "zoom_reset": SetActiveZoom(1.0f); break;
                case "print": _activeHost?.PrintPage(); break;
                case "source": OnViewSourceClick(this, new RoutedEventArgs()); break;
                case "diagnostics": _activeHost?.DumpDiagnostics(); break;
                case "clear_history": _dataService.ClearHistory(); RefreshHistoryPage(); break;
                case "close_tab":
                    if (BrowserTabView.SelectedItem is TabViewItem tab) CloseTabItem(tab);
                    break;
            }
            ViewportFocusSink.Focus(FocusState.Programmatic);
        }

        private void NavigateActiveTab(string rawInput)
        {
            if (_activeHost == null) return;
            string trimmed = (rawInput ?? string.Empty).Trim();
            if (trimmed.StartsWith("servo://", StringComparison.OrdinalIgnoreCase))
            {
                OpenInternalPage(trimmed.ToLowerInvariant());
                return;
            }

            string url = NormalizeOmniboxInput(trimmed);
            _activeHost.Session.Url = url;
            _activeHost.Session.Title = url;
            if (BrowserTabView.SelectedItem is TabViewItem tab)
            {
                tab.Header = _activeHost.Session.IsPrivate ? $"[Private] {url}" : url;
                tab.IconSource = new FontIconSource { Glyph = _activeHost.Session.IsPrivate ? "\uE72E" : "\uE774" };
            }
            Omnibox.Text = url;
            UpdateToolbarFromSession(_activeHost.Session);
            UpdateViewportBounds();
            _activeHost.Load(url);
            ViewportFocusSink.Focus(FocusState.Programmatic);
        }

        private void OnOmniboxTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                string text = (sender.Text ?? string.Empty).Trim();
                var list = new List<BrowserDataService.OmniboxSuggestion>();
                if (text.StartsWith(">", StringComparison.Ordinal))
                {
                    string term = text.Substring(1).Trim();
                    foreach (var c in MasterCommands)
                    {
                        if (string.IsNullOrEmpty(term) || c.Label.Contains(term, StringComparison.OrdinalIgnoreCase))
                        {
                            list.Add(new BrowserDataService.OmniboxSuggestion(c.Label, c.CommandKey, IsCommand: true));
                        }
                    }
                }
                else
                {
                    list.AddRange(_dataService.GetSuggestions(text));
                    if (text.Length >= 2)
                    {
                        foreach (var c in MasterCommands.Where(c => c.Label.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(3))
                        {
                            list.Add(new BrowserDataService.OmniboxSuggestion(c.Label, c.CommandKey, IsCommand: true));
                        }
                    }
                }
                sender.ItemsSource = list;
            }
        }

        private void OnOmniboxGotFocus(object sender, RoutedEventArgs e)
        {
            // Keep editing ergonomic on focus.
        }

        private void OnBackClick(object sender, RoutedEventArgs e) => _activeHost?.GoBack();
        private void OnForwardClick(object sender, RoutedEventArgs e) => _activeHost?.GoForward();
        private void OnReloadClick(object sender, RoutedEventArgs e)
        {
            if (_activeHost == null) return;
            if (_activeHost.Session.IsLoading) _activeHost.Stop();
            else _activeHost.Reload();
        }
        private void OnHomeClick(object sender, RoutedEventArgs e) => OpenInternalPage(HomeUrl);

        private void OnBookmarkClick(object sender, RoutedEventArgs e)
        {
            if (_activeHost == null) return;
            _dataService.ToggleBookmark(_activeHost.Session.Url, _activeHost.Session.Title);
            UpdateBookmarkIcon();
        }

        private void OnToggleFindClick(object sender, RoutedEventArgs e)
        {
            bool show = FindBar.Visibility == Visibility.Collapsed;
            FindBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            UpdateViewportBounds();
            if (show)
            {
                FindTextBox.Focus(FocusState.Programmatic);
            }
            else if (_activeHost != null && _activeFindId >= 0)
            {
                ServoCapi.servo_webview_find_clear(_activeHost.WebView, _activeFindId);
                _activeFindId = -1;
                FindCountLabel.Text = string.Empty;
            }
        }

        private void OnCloseFindClick(object sender, RoutedEventArgs e)
        {
            FindBar.Visibility = Visibility.Collapsed;
            if (_activeHost != null && _activeFindId >= 0)
            {
                ServoCapi.servo_webview_find_clear(_activeHost.WebView, _activeFindId);
                _activeFindId = -1;
            }
            UpdateViewportBounds();
        }

        private void OnFindTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_activeHost != null && _activeFindId >= 0)
            {
                ServoCapi.servo_webview_find_clear(_activeHost.WebView, _activeFindId);
            }
            _activeFindId = -1;
            if (string.IsNullOrEmpty(FindTextBox.Text))
            {
                FindCountLabel.Text = string.Empty;
                return;
            }
            RunFind(true);
        }

        private void RunFind(bool forward)
        {
            if (_activeHost == null || string.IsNullOrEmpty(FindTextBox.Text)) return;
            if (_activeFindId >= 0)
            {
                ServoCapi.servo_webview_find_next(_activeHost.WebView, _activeFindId, forward);
            }
            else
            {
                _activeFindId = ServoCapi.servo_webview_find(_activeHost.WebView, FindTextBox.Text, forward, false);
            }
        }

        private void OnFindNextClick(object sender, RoutedEventArgs e) => RunFind(true);
        private void OnFindPrevClick(object sender, RoutedEventArgs e) => RunFind(false);

        private void OnFindTextBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                RunFind(true);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Escape)
            {
                OnCloseFindClick(sender, e);
                e.Handled = true;
            }
        }

        private void OnResetZoomClick(object sender, RoutedEventArgs e) => SetActiveZoom(1.0f);

        private void SetActiveZoom(float zoom)
        {
            if (_activeHost == null) return;
            float clamped = Math.Clamp(zoom, 0.5f, 3.0f);
            _activeHost.SetZoom(clamped);
            StatusTextBlock.Text = $"Zoom: {Math.Round(clamped * 100)}%";
        }

        private void OnMenuNewTabClick(object sender, RoutedEventArgs e) => CreateNewTab(HomeUrl);
        private void OnNewPrivateTabClick(object sender, RoutedEventArgs e) => CreateNewTab(HomeUrl, isPrivate: true);
        private void OnZoomInClick(object sender, RoutedEventArgs e) { if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() + 0.1f); }
        private void OnZoomOutClick(object sender, RoutedEventArgs e) { if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() - 0.1f); }
        private void OnPrintClick(object sender, RoutedEventArgs e) => _activeHost?.PrintPage();
        private void OnDiagnosticsClick(object sender, RoutedEventArgs e) => _activeHost?.DumpDiagnostics();

        private void OnViewSourceClick(object sender, RoutedEventArgs e)
        {
            if (_activeHost == null || _modalOpen || RootGrid.XamlRoot == null) return;
            _activeHost.EvaluateAndShowSource(async source =>
            {
                if (_modalOpen || RootGrid.XamlRoot == null) return;
                _modalOpen = true;
                UpdateViewportBounds();
                try
                {
                    var box = new TextBox
                    {
                        Text = source,
                        IsReadOnly = true,
                        AcceptsReturn = true,
                        TextWrapping = TextWrapping.Wrap,
                        MaxHeight = 420,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                    };
                    var dialog = new ContentDialog
                    {
                        Title = "Page Source",
                        Content = box,
                        CloseButtonText = "Close",
                        XamlRoot = RootGrid.XamlRoot,
                    };
                    await dialog.ShowAsync();
                }
                finally
                {
                    _modalOpen = false;
                    UpdateViewportBounds();
                }
            });
        }

        private static string GetInternalPageTitle(string url) => url.ToLowerInvariant() switch
        {
            "servo://bookmarks" => "Bookmarks",
            "servo://history" => "History",
            "servo://settings" => "Settings",
            _ => "New Tab",
        };

        private void OpenInternalPage(string servoUrl)
        {
            foreach (var kvp in _tabs)
            {
                if (string.Equals(kvp.Value.Session.Url, servoUrl, StringComparison.OrdinalIgnoreCase))
                {
                    BrowserTabView.SelectedItem = kvp.Key;
                    UpdateViewportBounds();
                    return;
                }
            }
            CreateNewTab(servoUrl);
            UpdateViewportBounds();
        }

        private void UpdateInternalPageVisibility()
        {
            string url = _activeHost?.Session.Url ?? string.Empty;
            bool showNewTab = string.Equals(url, "servo://newtab", StringComparison.OrdinalIgnoreCase);
            bool showBookmarks = string.Equals(url, "servo://bookmarks", StringComparison.OrdinalIgnoreCase);
            bool showHistory = string.Equals(url, "servo://history", StringComparison.OrdinalIgnoreCase);
            bool showSettings = string.Equals(url, "servo://settings", StringComparison.OrdinalIgnoreCase);

            NewTabPagePanel.Visibility = showNewTab ? Visibility.Visible : Visibility.Collapsed;
            BookmarksPagePanel.Visibility = showBookmarks ? Visibility.Visible : Visibility.Collapsed;
            HistoryPagePanel.Visibility = showHistory ? Visibility.Visible : Visibility.Collapsed;
            SettingsPagePanel.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;

            if (showNewTab) RefreshNewTabPage();
            else if (showBookmarks) RefreshBookmarksPage();
            else if (showHistory) RefreshHistoryPage();
            else if (showSettings) RefreshSettingsPage();
        }

        private void RefreshNewTabPage()
        {
            bool isPrivate = _activeHost?.Session.IsPrivate == true;
            NewTabTitleText.Text = isPrivate ? "Private Tab" : "Servo Browser";
            NewTabSubtitleText.Text = isPrivate
                ? "Private browsing — cookies & history are not saved"
                : "Fast, private, native Windows browsing";
            NewTabSearchBox.Text = string.Empty;
        }

        private void RefreshBookmarksPage()
        {
            string filter = (BookmarksSearchBox.Text ?? string.Empty).Trim();
            BookmarksPageList.Items.Clear();
            var items = _dataService.GetBookmarks()
                .Where(b => string.IsNullOrEmpty(filter) || b.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (items.Count == 0)
            {
                BookmarksPageList.Items.Add("No bookmarks yet. Click the star icon in the address bar to bookmark a page.");
                return;
            }
            foreach (var b in items)
            {
                BookmarksPageList.Items.Add(b);
            }
        }

        private void RefreshHistoryPage()
        {
            string filter = (HistorySearchBox.Text ?? string.Empty).Trim();
            HistoryPageList.Items.Clear();
            var items = _dataService.GetHistory()
                .Where(h => string.IsNullOrEmpty(filter) || h.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (items.Count == 0)
            {
                HistoryPageList.Items.Add("No browsing history yet.");
                return;
            }
            foreach (var h in items)
            {
                HistoryPageList.Items.Add(h);
            }
        }

        private void RefreshSettingsPage()
        {
            _updatingSettingsUi = true;
            try
            {
                SettingsThemeCombo.SelectedIndex = RootGrid.RequestedTheme == ElementTheme.Dark ? 1 : 0;
                SettingsVerticalTabsToggle.IsOn = VerticalTabsPanel.Visibility == Visibility.Visible;
                SettingsCrashToggle.IsOn = CrashTelemetryService.IsOptedIn;
                bool sandboxed = ServoCapi.servo_capi_is_sandboxing_supported();
                SettingsAboutText.Text = $"Servo Browser (WinUI 3 + Gecko/Servo C API)\nOS Renderer Sandbox: {(sandboxed ? "Supported" : "Mitigations active")}\nProfile & logs: {System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ServoBrowser")}";
            }
            finally
            {
                _updatingSettingsUi = false;
            }
        }

        private void OnLibraryClick(object sender, RoutedEventArgs e) => OpenInternalPage("servo://history");
        private void OnHistoryClick(object sender, RoutedEventArgs e) => OpenInternalPage("servo://history");
        private void OnBookmarksClick(object sender, RoutedEventArgs e) => OpenInternalPage("servo://bookmarks");
        private void OnSettingsClick(object sender, RoutedEventArgs e) => OpenInternalPage("servo://settings");

        private void OnNewTabSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            string query = (args.ChosenSuggestion as string ?? args.QueryText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(query)) return;

            bool looksLikeUrl = query.Contains("://", StringComparison.Ordinal) ||
                (!query.Contains(' ') && (query.Contains('.') || query.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)));
            if (looksLikeUrl || query.StartsWith("servo://", StringComparison.OrdinalIgnoreCase))
            {
                NavigateActiveTab(query);
                return;
            }

            string prefix = (NewTabEngineCombo.SelectedItem as ComboBoxItem)?.Tag as string
                ?? "https://duckduckgo.com/html/?q=";
            NavigateActiveTab(prefix + Uri.EscapeDataString(query));
        }

        private void OnQuickLinkClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string url)
            {
                NavigateActiveTab(url);
            }
        }

        private void OnBookmarksSearchChanged(object sender, TextChangedEventArgs e) => RefreshBookmarksPage();

        private void OnBookmarkPageItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is string url && !url.StartsWith("No bookmarks", StringComparison.Ordinal))
            {
                NavigateActiveTab(url);
            }
        }

        private void OnHistorySearchChanged(object sender, TextChangedEventArgs e) => RefreshHistoryPage();

        private void OnHistoryPageItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is string url && !url.StartsWith("No browsing", StringComparison.Ordinal))
            {
                NavigateActiveTab(url);
            }
        }

        private void OnClearHistoryClick(object sender, RoutedEventArgs e)
        {
            _dataService.ClearHistory();
            RefreshHistoryPage();
        }

        private void OnSettingsThemeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingSettingsUi) return;
            bool dark = SettingsThemeCombo.SelectedIndex == 1;
            RootGrid.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
            foreach (var host in _tabs.Values)
            {
                host.NotifyTheme(dark);
            }
        }

        private void OnSettingsVerticalTabsToggled(object sender, RoutedEventArgs e)
        {
            if (_updatingSettingsUi) return;
            bool wantVertical = SettingsVerticalTabsToggle.IsOn;
            bool isVertical = VerticalTabsPanel.Visibility == Visibility.Visible;
            if (wantVertical != isVertical)
            {
                OnToggleVerticalTabsClick(sender, e);
            }
        }

        private void OnSettingsCrashToggled(object sender, RoutedEventArgs e)
        {
            if (_updatingSettingsUi) return;
            CrashTelemetryService.IsOptedIn = SettingsCrashToggle.IsOn;
        }

        private void OnOpenLogsFolderClick(object sender, RoutedEventArgs e)
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ServoBrowser");
            System.IO.Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true,
            });
        }

        private void OnViewportClicked()
        {
            ViewportFocusSink.Focus(FocusState.Programmatic);
        }

        private bool IsTextInputFocused()
        {
            if (_modalOpen) return true;
            if (Omnibox.FocusState != FocusState.Unfocused || FindTextBox.FocusState != FocusState.Unfocused) return true;
            if (RootGrid.XamlRoot == null) return false;
            var focused = FocusManager.GetFocusedElement(RootGrid.XamlRoot);
            return focused is TextBox || focused is AutoSuggestBox;
        }

        private static uint GetServoModifiers()
        {
            uint mod = 0;
            if (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
                mod |= ServoCapi.SERVO_MODIFIER_CONTROL;
            if (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
                mod |= ServoCapi.SERVO_MODIFIER_SHIFT;
            if (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
                mod |= ServoCapi.SERVO_MODIFIER_ALT;
            return mod;
        }

        private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.F5)
            {
                _activeHost?.Reload();
                e.Handled = true;
                return;
            }

            uint mods = GetServoModifiers();
            bool isAlt = (mods & ServoCapi.SERVO_MODIFIER_ALT) != 0;
            bool isCtrl = (mods & ServoCapi.SERVO_MODIFIER_CONTROL) != 0;
            bool isShift = (mods & ServoCapi.SERVO_MODIFIER_SHIFT) != 0;

            if (isAlt)
            {
                if (e.Key == VirtualKey.Left) { _activeHost?.GoBack(); e.Handled = true; return; }
                if (e.Key == VirtualKey.Right) { _activeHost?.GoForward(); e.Handled = true; return; }
            }

            if (isCtrl)
            {
                if (e.Key == VirtualKey.T)
                {
                    CreateNewTab(HomeUrl);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.N && isShift)
                {
                    CreateNewTab(HomeUrl, isPrivate: true);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.O && isShift)
                {
                    OpenInternalPage("servo://bookmarks");
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.P)
                {
                    _activeHost?.PrintPage();
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.U)
                {
                    OnViewSourceClick(sender, e);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.W && BrowserTabView.SelectedItem is TabViewItem activeTab)
                {
                    CloseTabItem(activeTab);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.Tab && BrowserTabView.TabItems.Count > 1)
                {
                    int next = isShift
                        ? (BrowserTabView.SelectedIndex - 1 + BrowserTabView.TabItems.Count) % BrowserTabView.TabItems.Count
                        : (BrowserTabView.SelectedIndex + 1) % BrowserTabView.TabItems.Count;
                    BrowserTabView.SelectedIndex = next;
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.R)
                {
                    _activeHost?.Reload();
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.H)
                {
                    OpenInternalPage("servo://history");
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.L)
                {
                    Omnibox.Focus(FocusState.Programmatic);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.F)
                {
                    OnToggleFindClick(sender, e);
                    e.Handled = true;
                }
                else if (e.Key == (VirtualKey)187 || e.Key == VirtualKey.Add)
                {
                    if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() + 0.1f);
                    e.Handled = true;
                }
                else if (e.Key == (VirtualKey)189 || e.Key == VirtualKey.Subtract)
                {
                    if (_activeHost != null) SetActiveZoom(_activeHost.GetZoom() - 0.1f);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.Number0 || e.Key == VirtualKey.NumberPad0)
                {
                    SetActiveZoom(1.0f);
                    e.Handled = true;
                }
                else if (e.Key == VirtualKey.D && isShift)
                {
                    _activeHost?.DumpDiagnostics();
                    e.Handled = true;
                }
                if (e.Handled) return;
            }

            if (!IsTextInputFocused() && _activeHost != null && !_activeHost.Session.IsInternalPage)
            {
                var (keyName, codeName) = VirtualKeyToWebKeyAndCode(e.Key, isCtrl);
                if (!string.IsNullOrEmpty(keyName))
                {
                    _activeHost.SendKeyEvent(ServoCapi.SERVO_KEY_EVENT_DOWN, keyName, codeName, mods, e.KeyStatus.WasKeyDown);
                    e.Handled = true;
                }
            }
        }

        private void OnRootKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (IsTextInputFocused() || _activeHost == null || _activeHost.Session.IsInternalPage) return;
            uint mods = GetServoModifiers();
            bool isCtrl = (mods & ServoCapi.SERVO_MODIFIER_CONTROL) != 0;
            var (keyName, codeName) = VirtualKeyToWebKeyAndCode(e.Key, isCtrl);
            if (!string.IsNullOrEmpty(keyName))
            {
                _activeHost.SendKeyEvent(ServoCapi.SERVO_KEY_EVENT_UP, keyName, codeName, mods, false);
                e.Handled = true;
            }
        }

        private void OnRootCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
        {
            if (IsTextInputFocused() || _activeHost == null || _activeHost.Session.IsInternalPage) return;
            uint mods = GetServoModifiers();
            if ((mods & ServoCapi.SERVO_MODIFIER_CONTROL) != 0) return;

            char ch = e.Character;
            if (!char.IsControl(ch))
            {
                string s = ch.ToString();
                _activeHost.SendKeyEvent(ServoCapi.SERVO_KEY_EVENT_DOWN, s, s, mods, false);
                e.Handled = true;
            }
        }

        private static (string key, string code) VirtualKeyToWebKeyAndCode(VirtualKey key, bool isCtrl)
        {
            if (isCtrl && key >= VirtualKey.A && key <= VirtualKey.Z)
            {
                char ch = (char)('a' + (key - VirtualKey.A));
                char upper = char.ToUpperInvariant(ch);
                return (ch.ToString(), $"Key{upper}");
            }
            if (isCtrl && key >= VirtualKey.Number0 && key <= VirtualKey.Number9)
            {
                char d = (char)('0' + (key - VirtualKey.Number0));
                return (d.ToString(), $"Digit{d}");
            }
            return key switch
            {
                VirtualKey.Back => ("Backspace", "Backspace"),
                VirtualKey.Tab => ("Tab", "Tab"),
                VirtualKey.Enter => ("Enter", "Enter"),
                VirtualKey.Escape => ("Escape", "Escape"),
                VirtualKey.PageUp => ("PageUp", "PageUp"),
                VirtualKey.PageDown => ("PageDown", "PageDown"),
                VirtualKey.End => ("End", "End"),
                VirtualKey.Home => ("Home", "Home"),
                VirtualKey.Left => ("ArrowLeft", "ArrowLeft"),
                VirtualKey.Up => ("ArrowUp", "ArrowUp"),
                VirtualKey.Right => ("ArrowRight", "ArrowRight"),
                VirtualKey.Down => ("ArrowDown", "ArrowDown"),
                VirtualKey.Delete => ("Delete", "Delete"),
                _ => (string.Empty, string.Empty),
            };
        }

        private void OnWindowClosed(object sender, WindowEventArgs args)
        {
            _animTimer.Stop();
            foreach (var host in _tabs.Values)
            {
                host.Dispose();
            }
            _tabs.Clear();
            App.StopEventLoopAndFree();
        }
    }
}
