using EasyMockLib.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml.Linq;

namespace EasyMock.UI
{
    public enum NodeTypes
    {
        LogFile,
        MockFile,
        MockItem
    }
    /// <summary>
    /// Search result shown under a mock in the tree: which fields matched, and an optional
    /// one-line snippet split into the text before, the matched text itself, and the text after.
    /// </summary>
    public sealed record SearchMatchInfo(string Locations, string? Before, string? Match, string? After)
    {
        public bool HasSnippet => Match != null;
    }

    public class MockTreeNode : INotifyPropertyChanged
    {
        /// <summary>
        /// HTTP methods that can carry a request body, and therefore support the
        /// "Manage Properties" matching-property checklist.
        /// </summary>
        public static readonly HashSet<string> BodyBearingHttpMethods = new(StringComparer.OrdinalIgnoreCase)
        {
            "POST", "PUT", "PATCH", "DELETE"
        };

        /// <summary>
        /// Whether the "Manage Properties" matching checklist applies to this mock node -
        /// REST requests only if the HTTP method carries a body, SOAP requests always
        /// (every SOAP operation has a soap:Body payload).
        /// </summary>
        public static bool SupportsManageProperties(MockNode mockNode)
        {
            return mockNode.ServiceType switch
            {
                ServiceType.REST => BodyBearingHttpMethods.Contains(mockNode.MethodName),
                ServiceType.SOAP => true,
                _ => false
            };
        }

        public ObservableCollection<MockTreeNode> Children { get; set; } = [];
        public MockTreeNode? Parent { get; set; }
        public object? Tag { get; set; }
        public string Header
        {
            get
            {
                if (Tag is MockFileNode fileNode)
                {
                    return Path.GetFileNameWithoutExtension(fileNode.MockFile);
                }
                else if (Tag is MockNode mockNode)
                {
                    return $"{mockNode.Url} - {mockNode.MethodName}";
                }
                return "";
            }
        }

        public string? ToolTip
        {
            get
            {
                if (Tag is MockFileNode fileNode)
                {
                    return null;
                }
                else if (Tag is MockNode mockNode)
                {
                    return !string.IsNullOrEmpty(mockNode.Description) ? mockNode.Description : null;
                }
                return null;
            }
        }

        public MockTreeNode(MockFileNode fileNode, NodeTypes nodeType)
        {
            NodeType = nodeType;
            Tag = fileNode;

            foreach (MockNode node in fileNode.Nodes)
            {
                var child = new MockTreeNode(node) { Parent = this };
                this.Children.Add(child);
            }
        }

        public MockTreeNode(MockNode node)
        {
            NodeType = NodeTypes.MockItem;
            Tag = node;
        }

        public Visibility MockNodeMenuItemVisibility
        {
            get
            {
                return NodeType == NodeTypes.MockItem ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public Visibility MockFileMenuItemVisibility
        {
            get
            {
                return NodeType == NodeTypes.MockFile ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public Visibility ManagePropertiesMenuItemVisibility
        {
            get
            {
                if (NodeType == NodeTypes.MockItem && Tag is MockNode mockNode)
                {
                    return SupportsManageProperties(mockNode) ? Visibility.Visible : Visibility.Collapsed;
                }
                return Visibility.Collapsed;
            }
        }

        public Visibility SaveMenuItemVisibility
        {
            get
            {
                return IsDirty && NodeType != NodeTypes.MockItem ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private bool _isNew;
        public bool IsNew
        {
            get => _isNew;
            set
            {
                if (_isNew != value)
                {
                    _isNew = value;
                    OnPropertyChanged(nameof(IsNew));
                }
            }
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        private bool _isDirty;
        public bool IsDirty
        {
            get => _isDirty;
            set
            {
                if (_isDirty != value)
                {
                    _isDirty = value;
                    OnPropertyChanged(nameof(IsDirty));
                    OnPropertyChanged(nameof(SaveMenuItemVisibility));
                }
            }
        }

        public bool IsEnabled
        {
            get
            {
                if (Tag is MockNode mockNode && mockNode != null)
                {
                    return mockNode.IsEnabled;
                }
                return true;
            }
            set
            {
                if (Tag is MockNode mockNode && mockNode != null)
                {
                    if (mockNode.IsEnabled != value)
                    {
                        mockNode.IsEnabled = value;
                        IsDirty = true;
                        OnPropertyChanged(nameof(IsEnabled));
                    }
                }
            }
        }

        public NodeTypes NodeType { get; set; }

        public bool IsErrorStatusCode
        {
            get
            {
                if (Tag is MockNode mockNode && mockNode.Response != null)
                    return mockNode.Response.StatusCode != HttpStatusCode.OK &&
                        mockNode.Response.StatusCode != HttpStatusCode.Created &&
                        mockNode.Response.StatusCode != HttpStatusCode.NoContent;
                else return false;
            }
        }

        private bool _isHovered;
        public bool IsHovered
        {
            get => _isHovered;
            set
            {
                if (_isHovered != value)
                {
                    _isHovered = value;
                    OnPropertyChanged(nameof(IsHovered));
                }
            }
        }

        private bool _isVisible = true;
        /// <summary>
        /// Whether this node passes the current tree search filter.
        /// </summary>
        public bool IsVisible
        {
            get => _isVisible;
            set
            {
                if (_isVisible != value)
                {
                    _isVisible = value;
                    OnPropertyChanged(nameof(IsVisible));
                }
            }
        }

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    OnPropertyChanged(nameof(IsExpanded));
                }
            }
        }

        /// <summary>
        /// Case-insensitive substring search. File nodes match on file name; mock nodes match on
        /// URL, method, description, request body and response body.
        /// </summary>
        public bool MatchesSearch(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }
            if (Tag is MockFileNode fileNode)
            {
                return Contains(Path.GetFileNameWithoutExtension(fileNode.MockFile), text);
            }
            if (Tag is MockNode mockNode)
            {
                return Contains(mockNode.Url, text)
                    || Contains(mockNode.MethodName, text)
                    || Contains(mockNode.Description, text)
                    || Contains(mockNode.Request?.RequestBody?.Content, text)
                    || Contains(mockNode.Response?.ResponseBody?.Content, text);
            }
            return false;
        }

        private static bool Contains(string? value, string text)
            => value != null && value.Contains(text, StringComparison.OrdinalIgnoreCase);

        private SearchMatchInfo? _searchMatch;
        /// <summary>
        /// Where the current search text was found in this mock, shown under the node in the tree.
        /// Null when there is no search, or this mock has no match of its own.
        /// </summary>
        public SearchMatchInfo? SearchMatch
        {
            get => _searchMatch;
            set
            {
                if (_searchMatch != value)
                {
                    _searchMatch = value;
                    OnPropertyChanged(nameof(SearchMatch));
                }
            }
        }

        /// <summary>
        /// Finds which fields of this mock contain <paramref name="text"/> and how often, plus a
        /// snippet around the first match in a field that isn't already visible in the tree header.
        /// Returns null if nothing matches.
        /// </summary>
        public SearchMatchInfo? FindSearchMatch(string text)
        {
            if (string.IsNullOrEmpty(text) || Tag is not MockNode mockNode)
            {
                return null;
            }
            var fields = new (string Label, string? Value, bool ShownInHeader)[]
            {
                ("URL", mockNode.Url, true),
                ("Method", mockNode.MethodName, true),
                ("Description", mockNode.Description, false),
                ("Request body", mockNode.Request?.RequestBody?.Content, false),
                ("Response body", mockNode.Response?.ResponseBody?.Content, false),
            };

            var locations = new List<string>();
            SearchMatchInfo? snippet = null;
            foreach (var (label, value, shownInHeader) in fields)
            {
                var count = CountOccurrences(value, text, out var firstIndex);
                if (count == 0)
                {
                    continue;
                }
                locations.Add(count == 1 ? label : $"{label} ×{count}");
                if (snippet == null && !shownInHeader)
                {
                    snippet = MakeSnippet(value!, firstIndex, text.Length);
                }
            }
            if (locations.Count == 0)
            {
                return null;
            }
            var summary = "Found in " + string.Join(", ", locations);
            return snippet == null
                ? new SearchMatchInfo(summary, null, null, null)
                : snippet with { Locations = summary };
        }

        private static int CountOccurrences(string? value, string text, out int firstIndex)
        {
            firstIndex = -1;
            if (string.IsNullOrEmpty(value))
            {
                return 0;
            }
            int count = 0, index = 0;
            while ((index = value.IndexOf(text, index, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                if (count == 0)
                {
                    firstIndex = index;
                }
                count++;
                index += text.Length;
            }
            return count;
        }

        private static SearchMatchInfo MakeSnippet(string value, int index, int length, int context = 30)
        {
            var start = Math.Max(0, index - context);
            var end = Math.Min(value.Length, index + length + context);
            static string OneLine(string s) => Regex.Replace(s, @"\s+", " ");
            var before = (start > 0 ? "…" : "") + OneLine(value[start..index]).TrimStart();
            var match = value.Substring(index, length);
            var after = OneLine(value[(index + length)..end]).TrimEnd() + (end < value.Length ? "…" : "");
            return new SearchMatchInfo(string.Empty, before, match, after);
        }

        private bool _isDescendant;
        public bool IsDescendant
        {
            get => _isDescendant;
            set
            {
                if (_isDescendant != value)
                {
                    _isDescendant = value;
                    OnPropertyChanged(nameof(IsDescendant));
                }
            }
        }

        public void UpdateAncestorStates()
        {
            MockTreeNode? node = this.Parent as MockTreeNode;
            while (node != null)
            {
                node.IsHovered = this.IsHovered;
                node = node.Parent as MockTreeNode;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public void OnMockNodePropertyChanged(object? sender, string propertyName)
        {
            if (!string.IsNullOrEmpty(propertyName))
            {
                if (propertyName == nameof(MockNode.Url) || propertyName == nameof(MockNode.MethodName))
                {
                    OnPropertyChanged(nameof(Header));
                }
                if (propertyName == nameof(MockNode.MethodName))
                {
                    OnPropertyChanged(nameof(ManagePropertiesMenuItemVisibility));
                }
                if (propertyName == nameof(Response.StatusCode))
                {
                    OnPropertyChanged(nameof(IsErrorStatusCode));
                }
                OnPropertyChanged(propertyName);
            }
        }
    }
}
