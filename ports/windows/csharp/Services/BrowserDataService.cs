// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ServoBrowser.WinUI.Services
{
    public sealed class BrowserDataService
    {
        private sealed class BrowserStore
        {
            public List<string> Bookmarks { get; set; } = new();
            public List<string> History { get; set; } = new();
        }

        private readonly string _storePath;
        private readonly BrowserStore _store;

        public BrowserDataService()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ServoBrowser");
            Directory.CreateDirectory(dir);
            _storePath = Path.Combine(dir, "winui_profile.json");
            _store = LoadStore();
        }

        public bool IsBookmarked(string url) =>
            !string.IsNullOrWhiteSpace(url) &&
            _store.Bookmarks.Contains(url, StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> GetBookmarks() => _store.Bookmarks;

        public IReadOnlyList<string> GetHistory() => _store.History;

        public void ToggleBookmark(string url, string title)
        {
            if (string.IsNullOrWhiteSpace(url) || url.StartsWith("servo://", StringComparison.OrdinalIgnoreCase)) return;
            int idx = _store.Bookmarks.FindIndex(b => string.Equals(b, url, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _store.Bookmarks.RemoveAt(idx);
            }
            else
            {
                _store.Bookmarks.Add(url);
            }
            SaveStore();
        }

        public void RemoveBookmark(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (_store.Bookmarks.RemoveAll(b => string.Equals(b, url, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                SaveStore();
            }
        }

        public void ClearHistory()
        {
            _store.History.Clear();
            SaveStore();
        }

        public void RecordHistory(string url, string title)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                url.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("servo://", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _store.History.RemoveAll(h => string.Equals(h, url, StringComparison.OrdinalIgnoreCase));
            _store.History.Insert(0, url);
            if (_store.History.Count > 200)
            {
                _store.History.RemoveRange(200, _store.History.Count - 200);
            }
            SaveStore();
        }

        public sealed record OmniboxSuggestion(string Display, string ActionValue, bool IsCommand = false)
        {
            public override string ToString() => Display;
        }

        public IEnumerable<OmniboxSuggestion> GetSuggestions(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return _store.Bookmarks.Take(5).Select(FormatUrlSuggestion);
            }

            return _store.Bookmarks
                .Concat(_store.History)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(FormatUrlSuggestion)
                .Where(s => s.Display.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            s.ActionValue.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(8);
        }

        private static OmniboxSuggestion FormatUrlSuggestion(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return new OmniboxSuggestion(url, url);
            }

            string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? uri.Host.Substring(4)
                : uri.Host;

            // Extract clean search query from Google, DuckDuckGo, Bing, YouTube, GitHub search URLs.
            string? searchQuery = ExtractSearchQuery(uri);
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                return new OmniboxSuggestion($"{searchQuery} — {host}", url);
            }

            string path = uri.AbsolutePath == "/" ? string.Empty : uri.AbsolutePath.TrimEnd('/');
            string display = $"{host}{path}";
            if (display.Length > 72) display = display.Substring(0, 69) + "...";
            return new OmniboxSuggestion(display, url);
        }

        private static string? ExtractSearchQuery(Uri uri)
        {
            if (string.IsNullOrEmpty(uri.Query)) return null;
            string host = uri.Host.ToLowerInvariant();
            bool isSearch = host.Contains("google.") || host.Contains("duckduckgo.") ||
                            host.Contains("bing.") || host.Contains("youtube.") || host.Contains("github.");
            if (!isSearch) return null;

            foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && (kv[0] == "q" || kv[0] == "search_query"))
                {
                    return Uri.UnescapeDataString(kv[1].Replace('+', ' '));
                }
            }
            return null;
        }

        private BrowserStore LoadStore()
        {
            try
            {
                if (File.Exists(_storePath))
                {
                    string json = File.ReadAllText(_storePath);
                    return JsonSerializer.Deserialize<BrowserStore>(json) ?? new BrowserStore();
                }
            }
            catch
            {
                // Start with an empty store if the profile file is corrupt or unreadable.
            }
            return new BrowserStore();
        }

        private void SaveStore()
        {
            try
            {
                string json = JsonSerializer.Serialize(_store, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_storePath, json);
            }
            catch
            {
                // Ignore transient disk write failures.
            }
        }
    }
}
