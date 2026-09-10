using EasyMockLib.Models;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Xml.Linq;

namespace EasyMock.UI
{
    public class PropertyManagerViewModel
    {
        public string Title { get; }
        public string RequestLabel { get; }
        public ObservableCollection<PropertyNode> RootProperties { get; } = [];

        /// <summary>
        /// False when the request body couldn't be parsed into any properties (not a JSON
        /// object for REST, or no recognizable soap:Body payload for SOAP).
        /// </summary>
        public bool HasProperties => RootProperties.Count > 0;

        public ICommand OkCommand { get; }

        /// <summary>
        /// Populated with the checked property paths once OK is pressed. Dot-separated for
        /// REST (JSON) requests, slash-separated for SOAP (XML) requests.
        /// </summary>
        public List<string> SelectedPaths { get; private set; } = [];

        public PropertyManagerViewModel(MockNode mockNode, IEnumerable<string>? existingPaths)
        {
            Title = $"Manage Properties - {mockNode.MethodName} {mockNode.Url}";
            RequestLabel = $"{mockNode.Url} - {mockNode.MethodName}";
            OkCommand = new RelayCommand<Window>(OnOk);

            var checkedPaths = new HashSet<string>(existingPaths ?? [], StringComparer.OrdinalIgnoreCase);

            var content = mockNode.Request?.RequestBody?.Content;
            if (!string.IsNullOrWhiteSpace(content))
            {
                if (mockNode.ServiceType == ServiceType.SOAP)
                {
                    BuildFromSoapXml(content.Trim(), checkedPaths, RootProperties);
                }
                else
                {
                    BuildFromJson(content.Trim(), checkedPaths, RootProperties);
                }
            }
        }

        // ----- REST (JSON) -----

        private static void BuildFromJson(string content, HashSet<string> checkedPaths, ObservableCollection<PropertyNode> root)
        {
            JToken? token;
            try
            {
                token = JToken.Parse(content);
            }
            catch
            {
                return;
            }

            if (token is JObject rootObject)
            {
                BuildJsonNodes(rootObject, string.Empty, null, root, checkedPaths);
            }
        }

        private static void BuildJsonNodes(JObject obj, string parentPath, PropertyNode? parentNode, ObservableCollection<PropertyNode> target, HashSet<string> checkedPaths, bool forceDisabled = false)
        {
            foreach (var property in obj.Properties())
            {
                var path = string.IsNullOrEmpty(parentPath) ? property.Name : $"{parentPath}.{property.Name}";
                var isArray = property.Value.Type == JTokenType.Array;
                var node = new PropertyNode(property.Name, path, parentNode, isArray: isArray, isSelectable: !forceDisabled && !isArray);
                target.Add(node);

                if (property.Value is JObject childObject && childObject.Properties().Any())
                {
                    // Nested object - recurse into its own properties.
                    BuildJsonNodes(childObject, path, node, node.Children, checkedPaths, forceDisabled);
                }
                else if (property.Value is JArray array && array.Count > 0 && array[0].Type == JTokenType.Object)
                {
                    // Array of objects - still show the shape of the first element for visibility,
                    // but everything under an array is disabled since matching against array
                    // contents isn't supported.
                    if (array[0] is JObject firstItem && firstItem.Properties().Any())
                    {
                        BuildJsonNodes(firstItem, path, node, node.Children, checkedPaths, forceDisabled: true);
                    }
                }
                // Everything else (string/number/bool/array-of-primitives/empty object) is treated as a leaf.

                if (node.IsSelectable && node.Children.Any(c => !c.IsSelectable))
                {
                    // This node isn't itself an array, but has one somewhere among its children -
                    // checking it would have to cascade-check that array too, which isn't
                    // supported, so it can't be checked either.
                    node.DowngradeToUnselectable();
                }

                FinalizeCheckedState(node, path, checkedPaths);
            }
        }

        // ----- SOAP (XML) -----

        private static void BuildFromSoapXml(string content, HashSet<string> checkedPaths, ObservableCollection<PropertyNode> root)
        {
            XElement envelope;
            try
            {
                envelope = XElement.Parse(content);
            }
            catch
            {
                return;
            }

            var body = envelope.Elements().FirstOrDefault(e => e.Name.LocalName == "Body");
            if (body == null) return;

            var bodyChildren = body.Elements().ToList();
            if (bodyChildren.Count == 1)
            {
                // Strip the single request-wrapper element (e.g. <GetProfileRequest>) from the
                // matching PATHS - its children keep contributing unprefixed paths, matching the
                // existing SoapServiceMatchingConfig.json style (e.g. "profileId", not
                // "GetProfileRequest/profileId"). It's still shown as a top-level, non-checkable
                // header node purely so every SOAP request has a visible root in the tree.
                var wrapper = bodyChildren[0];
                var wrapperNode = new PropertyNode(wrapper.Name.LocalName, string.Empty, null, isSelectable: false, isGroupHeader: true);
                BuildXmlNodes(wrapper, string.Empty, wrapperNode, wrapperNode.Children, checkedPaths);

                if (wrapperNode.Children.Count > 0)
                {
                    root.Add(wrapperNode);
                }
            }
            else if (bodyChildren.Count > 1)
            {
                // No single wrapper to strip - treat each top-level element under <Body> as its own node.
                BuildXmlNodes(body, string.Empty, null, root, checkedPaths);
            }
        }

        private static void BuildXmlNodes(XElement element, string parentPath, PropertyNode? parentNode, ObservableCollection<PropertyNode> target, HashSet<string> checkedPaths, bool forceDisabled = false)
        {
            // Group by local name first so repeated sibling elements (an XML "array", e.g.
            // multiple <Item> elements under the same parent) are represented as a single,
            // disabled node rather than one checkbox per occurrence.
            foreach (var group in element.Elements().GroupBy(e => e.Name.LocalName))
            {
                var occurrences = group.ToList();
                var isRepeated = occurrences.Count > 1;
                var name = group.Key;
                var path = string.IsNullOrEmpty(parentPath) ? name : $"{parentPath}/{name}";
                var node = new PropertyNode(name, path, parentNode, isArray: isRepeated, isSelectable: !forceDisabled && !isRepeated);
                target.Add(node);

                var representative = occurrences[0];
                if (representative.HasElements)
                {
                    BuildXmlNodes(representative, path, node, node.Children, checkedPaths, forceDisabled || isRepeated);
                }
                // Elements with only text content (or none) are treated as a leaf.

                if (node.IsSelectable && node.Children.Any(c => !c.IsSelectable))
                {
                    // This node isn't itself a repeated element, but has one somewhere among its
                    // children - checking it would have to cascade-check that too, which isn't
                    // supported, so it can't be checked either.
                    node.DowngradeToUnselectable();
                }

                FinalizeCheckedState(node, path, checkedPaths);
            }
        }

        // ----- Shared -----

        private static void FinalizeCheckedState(PropertyNode node, string path, HashSet<string> checkedPaths)
        {
            if (!node.IsSelectable)
            {
                return;
            }

            if (checkedPaths.Contains(path))
            {
                node.InitializeChecked(true);
            }
            else if (node.Children.Count > 0 && node.Children.All(c => c.IsChecked))
            {
                // All of this node's children ended up checked (either directly saved, or
                // themselves fully checked from their own children) - reflect that on the parent too.
                node.InitializeChecked(true);
            }
        }

        private void OnOk(Window? window)
        {
            var result = new List<string>();
            foreach (var node in RootProperties)
            {
                CollectSelectedPaths(node, result);
            }
            SelectedPaths = result.Distinct().ToList();

            if (window != null)
            {
                window.DialogResult = true;
                window.Close();
            }
        }

        /// <summary>
        /// Walks the tree top-down and records the path of the highest node whose entire
        /// subtree is checked, instead of every individual checked leaf beneath it - e.g.
        /// "paymentRequest.customer" instead of "paymentRequest.customer.id",
        /// "paymentRequest.customer.name", "paymentRequest.customer.address.street", etc.
        /// Only descends into a node's children when that node isn't itself fully selected,
        /// so no redundant descendant paths get recorded alongside a covering ancestor path.
        /// </summary>
        private static void CollectSelectedPaths(PropertyNode node, List<string> result)
        {
            if (node.IsSelectable && IsFullySelected(node))
            {
                result.Add(node.FullPath);
                return;
            }

            foreach (var child in node.Children)
            {
                CollectSelectedPaths(child, result);
            }
        }

        private static bool IsFullySelected(PropertyNode node)
        {
            // A selectable node's entire subtree is guaranteed to also be selectable (arrays
            // anywhere underneath would have downgraded this node too), so checking every leaf
            // is enough to confirm the whole thing is checked.
            return node.IsLeaf ? node.IsChecked : node.Leaves().All(leaf => leaf.IsChecked);
        }
    }
}