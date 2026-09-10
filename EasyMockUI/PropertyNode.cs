using System.Collections.ObjectModel;
using System.ComponentModel;

namespace EasyMock.UI
{
    /// <summary>
    /// Represents a single property (or property group) discovered inside a request's
    /// JSON body, displayed as a node inside the "Manage Properties" TreeView checklist.
    /// Checking a parent node automatically checks and locks all of its descendants; unchecking
    /// it releases and unchecks them again.
    /// </summary>
    public class PropertyNode : INotifyPropertyChanged
    {
        public string Name { get; }

        /// <summary>
        /// True for purely cosmetic grouping nodes (e.g. the outer SOAP request-wrapper element)
        /// that are shown for visual context but never participate in matching or cascading.
        /// </summary>
        public bool IsGroupHeader { get; }

        /// <summary>
        /// Display text for the checkbox - same as <see cref="Name"/> except for nodes that
        /// can't be checked, which get a small suffix explaining why.
        /// </summary>
        public string DisplayName
        {
            get
            {
                if (IsSelectable || IsGroupHeader) return Name;
                return IsArray
                    ? $"{Name} (array - not configurable)"
                    : $"{Name} (contains an array - not configurable)";
            }
        }

        /// <summary>
        /// Dot-notation path (e.g. "paymentRequest.customer.address.street") matching the
        /// format used by RestServiceMatchingConfig.json.
        /// </summary>
        public string FullPath { get; }

        public PropertyNode? Parent { get; }
        public ObservableCollection<PropertyNode> Children { get; } = [];
        public bool IsLeaf => Children.Count == 0;

        /// <summary>
        /// True when this node itself represents an array (a JSON array, or a group of
        /// repeated XML sibling elements) - as opposed to being unselectable for some other
        /// reason (nested inside an array, or containing one among its own children).
        /// </summary>
        public bool IsArray { get; }

        /// <summary>
        /// False for array properties, anything nested inside an array, and any node that has
        /// an array anywhere among its own descendants (checking it would need to cascade-check
        /// that array too, which isn't supported) - so this node can never be checked.
        /// </summary>
        public bool IsSelectable { get; private set; }

        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set => SetChecked(value);
        }

        private bool _isUnlocked = true;
        /// <summary>
        /// False while a parent of this node is checked - the child is forced on and cannot
        /// be toggled independently until the parent is unchecked again. Also permanently
        /// false for non-selectable nodes.
        /// </summary>
        public bool IsEditable => IsSelectable && _isUnlocked;

        public PropertyNode(string name, string fullPath, PropertyNode? parent, bool isArray = false, bool isSelectable = true, bool isGroupHeader = false)
        {
            Name = name;
            FullPath = fullPath;
            Parent = parent;
            IsArray = isArray;
            IsSelectable = isSelectable;
            IsGroupHeader = isGroupHeader;
        }

        /// <summary>
        /// Called once, after this node's children have been built, if any of those children
        /// turned out to be unselectable (whether directly an array, nested in one, or - via
        /// this same call further down the tree - itself containing one). Downgrading here
        /// naturally propagates all the way up to every ancestor.
        /// </summary>
        public void DowngradeToUnselectable()
        {
            if (!IsSelectable) return;
            IsSelectable = false;
            OnPropertyChanged(nameof(IsSelectable));
            OnPropertyChanged(nameof(IsEditable));
            OnPropertyChanged(nameof(DisplayName));
        }

        private void SetChecked(bool value)
        {
            if (!IsSelectable) return;
            if (_isChecked == value) return;

            _isChecked = value;
            OnPropertyChanged(nameof(IsChecked));

            foreach (var child in Children)
            {
                if (!child.IsSelectable) continue;

                child.SetUnlocked(!value);
                child.SetChecked(value);
            }
        }

        private void SetUnlocked(bool value)
        {
            if (_isUnlocked == value) return;
            _isUnlocked = value;
            OnPropertyChanged(nameof(IsEditable));
        }

        /// <summary>
        /// Used only while building the tree, to pre-check a node (and cascade to its
        /// children) based on a previously-saved matching configuration. No-op for
        /// non-selectable nodes.
        /// </summary>
        public void InitializeChecked(bool value) => SetChecked(value);

        /// <summary>
        /// Every leaf beneath (and including) this node.
        /// </summary>
        public IEnumerable<PropertyNode> Leaves()
        {
            if (IsLeaf)
            {
                yield return this;
            }
            else
            {
                foreach (var child in Children)
                {
                    foreach (var leaf in child.Leaves())
                    {
                        yield return leaf;
                    }
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}