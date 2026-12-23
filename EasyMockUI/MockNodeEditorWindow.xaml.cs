using MahApps.Metro.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace EasyMock.UI
{
    public partial class MockNodeEditorWindow : MetroWindow
    {
        // Index of the match currently selected; -1 before the first one is shown.
        private int _currentMatch = -1;

        public MockNodeEditorWindow()
        {
            InitializeComponent();
            DataContext = new MockNodeEditorViewModel();
            Loaded += OnLoaded;
            PreviewKeyDown += OnPreviewKeyDown;
        }

        private string? SearchText =>
            DataContext is MockNodeEditorViewModel { HasSearchText: true } vm ? vm.SearchText!.Trim() : null;

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (SearchText == null)
            {
                return;
            }
            // Wait until bindings and layout are done so the text boxes can be scrolled.
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => GoToMatch(+1));
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F3 && SearchText != null)
            {
                GoToMatch(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : +1);
                e.Handled = true;
            }
        }

        /// <summary>
        /// All matches in the editable fields, in on-screen order. Recomputed on each move so
        /// that edits made in the window are taken into account.
        /// </summary>
        private List<(TextBox Box, int Index)> FindMatches(string searchText)
        {
            var matches = new List<(TextBox, int)>();
            foreach (var box in new[] { MethodNameBox, UrlBox, RequestBodyBox, ResponseBodyBox, DescriptionBox })
            {
                var text = box.Text ?? string.Empty;
                var index = 0;
                while ((index = text.IndexOf(searchText, index, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    matches.Add((box, index));
                    index += searchText.Length;
                }
            }
            return matches;
        }

        private void GoToMatch(int direction)
        {
            var searchText = SearchText;
            if (searchText == null)
            {
                return;
            }
            var matches = FindMatches(searchText);
            if (matches.Count == 0)
            {
                _currentMatch = -1;
                SearchStatus.Text = $"No matches for \"{searchText}\" in the editable fields of this mock.";
                return;
            }

            _currentMatch = ((_currentMatch + direction) % matches.Count + matches.Count) % matches.Count;
            var (box, index) = matches[_currentMatch];

            box.Focus();
            box.Select(index, searchText.Length);
            var line = box.GetLineIndexFromCharacterIndex(index);
            if (line >= 0)
            {
                box.ScrollToLine(line);
            }
            var rect = box.GetRectFromCharacterIndex(index);
            if (!rect.IsEmpty)
            {
                box.ScrollToHorizontalOffset(Math.Max(0, box.HorizontalOffset + rect.Left - box.ActualWidth / 3));
            }
            box.BringIntoView();

            SearchStatus.Text = $"Match {_currentMatch + 1} of {matches.Count} for \"{searchText}\" "
                + $"(in {FieldName(box)}). F3: next · Shift+F3: previous";
        }

        private string FieldName(TextBox box) =>
            box == MethodNameBox ? "Method Name"
            : box == UrlBox ? "Url"
            : box == RequestBodyBox ? "Request Body"
            : box == ResponseBodyBox ? "Response Body"
            : "Description";
    }
}
