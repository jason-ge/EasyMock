namespace EasyMock.UI
{
    public interface IWindowService
    {
        bool ConfirmCloseWithUnsavedChanges();
        bool OpenMockNodeEditWindow(ref MockNodeEditorViewModel viewModel);
        bool OpenNewMockFileWindow(ref NewMockFileViewModel viewModel);
        bool OpenPropertyManagerWindow(ref PropertyManagerViewModel viewModel);
        void ChangeTheme(string theme);
        void DisplayStartupErrors(string message);
        void Shutdown();
        void DispatcherInvoke(Action action);
    }
}