using EasyMockLib.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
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
