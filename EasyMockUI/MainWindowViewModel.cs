using EasyMockLib;
using EasyMockLib.MatchingPolicies;
using EasyMockLib.Models;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace EasyMock.UI
{
    public class MainWindowViewModel : INotifyPropertyChanged
    {
        private const string RestServiceMatchingConfigFile = "RestServiceMatchingConfig.json";
        private const string SoapServiceMatchingConfigFile = "SoapServiceMatchingConfig.json";
        private readonly string _appRootFolder;
        private readonly string _mockConfigFolder;
        private readonly string _mockFileFolder;
        private readonly string _theme;
        private readonly string _bindingPortNumber;
        private readonly string _qaHost;
        private readonly string _qaCredential;

        private readonly Dictionary<string, Dictionary<string, List<string>>> _restMatchConfig;
        private readonly Dictionary<string, Dictionary<string, List<string>>> _soapMatchConfig;

        private readonly IWindowService _windowService;
        private readonly IFileDialogService _fileDialogService;
        private readonly StringBuilder _logOutput = new StringBuilder();
        private readonly MockRepository _mockRepository;
        private readonly List<string> _startupErrors = [];
        private MockNode? _copiedNode;

        private readonly HttpListener _listener;
        private CancellationTokenSource? tokenSource;

        public ObservableCollection<MockTreeNode> RootNodes { get; }
        public ObservableCollection<RequestResponsePair> RequestResponsePairs { get; } = [];
        public ICommand NewMockFileCommand { get; }
        public ICommand ClearLogCommand { get; }
        public ICommand LoadMockFileCommand { get; }
        public ICommand LoadDevLogCommand { get; }
        public ICommand StartServiceCommand { get; }
        public ICommand StopServiceCommand { get; }
        public ICommand TreeNodeDoubleClickCommand { get; }
        public ICommand TreeNodeRightClickCommand { get; }
        public ICommand WindowCloseCommand { get; }
        public ICommand ResponseBodyMouseEnterCommand { get; }
        public ICommand ResponseBodyMouseLeaveCommand { get; }
        public ICommand ResponseBodyDoubleClickCommand { get; }
        public ICommand ReplayInQACommand { get; }
        public ICommand CopyRequestResponsePairCommand { get; }
        public ICommand SaveLogCommand { get; }
        public ICommand? AddMockNodeCommand { get; }
        public ICommand? EditMockNodeCommand { get; }
        public ICommand? CopyMockNodeCommand { get; }
        public ICommand? PasteMockNodeCommand { get; }
        public ICommand? RefreshMockNodeCommand { get; }
        public ICommand? RemoveMockNodeCommand { get; }
        public ICommand? SaveMockNodeCommand { get; }
        public ICommand? ManagePropertiesCommand { get; }

        private bool _isServiceRunning;
        public bool IsServiceRunning
        {
            get { return _isServiceRunning; }
            set
            {
                _isServiceRunning = value;
                OnPropertyChanged(nameof(IsServiceRunning));
            }
        }

        private bool _isBusy = false;
        public bool IsBusy
        {
            get { return _isBusy; }
            set
            {
                _isBusy = value;
                OnPropertyChanged(nameof(IsBusy));
            }
        }

        private string _searchText = string.Empty;
        /// <summary>
        /// Text typed into the search box above the mock tree. Filters the tree as it changes.
        /// </summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                value ??= string.Empty;
                if (_searchText != value)
                {
                    _searchText = value;
                    OnPropertyChanged(nameof(SearchText));
                    ApplySearchFilter();
                }
            }
        }

        private string _searchSummary = string.Empty;
        public string SearchSummary
        {
            get => _searchSummary;
            private set
            {
                if (_searchSummary != value)
                {
                    _searchSummary = value;
                    OnPropertyChanged(nameof(SearchSummary));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string LogOutput
        {
            get => _logOutput.ToString();
        }

        public MainWindowViewModel(IFileDialogService fileDialogService, IWindowService windowService)
        {
            _windowService = windowService;
            _fileDialogService = fileDialogService;

            _appRootFolder = AssignAppRoot();
            _bindingPortNumber = AssignBindingPort();
            _mockConfigFolder = AssignMockConfigFolder();
            _mockFileFolder = AssignMockFileFolder();
            _qaCredential = App.Config["QACredential"] ?? string.Empty;
            _qaHost = App.Config["QAHost"] ?? string.Empty;
            _soapMatchConfig = LoadMatchingConfig(SoapServiceMatchingConfigFile);
            _restMatchConfig = LoadMatchingConfig(RestServiceMatchingConfigFile);
            _theme = App.Config["Theme"] ?? "Dark.Blue";
            _listener = new HttpListener { Prefixes = { $"http://localhost:{_bindingPortNumber}/" } };
            _mockRepository = new MockRepository(_restMatchConfig, _soapMatchConfig);
            _windowService.ChangeTheme(_theme);

            if (!string.IsNullOrEmpty(_mockFileFolder) && Directory.Exists(_mockFileFolder))
            {
                List<MockTreeNode> mockTreeNodes = [];
                foreach (var file in Directory.EnumerateFiles(_mockFileFolder, "*.xml"))
                {
                    var mockTreeNode = new MockTreeNode(new MockFileNode(file)
                    {
                        Nodes = ParseXML(file)
                    }, NodeTypes.MockFile);
                    mockTreeNodes.Add(mockTreeNode);
                }
                RootNodes = new ObservableCollection<MockTreeNode>(mockTreeNodes);
                SyncMockLookup();
            }

            ClearLogCommand = new RelayCommand<object?>(_ =>
            {
                RequestResponsePairs.Clear();
                lock (_logOutput) { _logOutput.Clear(); }
                OnPropertyChanged(nameof(RequestResponsePairs));
                OnPropertyChanged(nameof(LogOutput));
            }, _ => RequestResponsePairs.Count > 0 || _logOutput.Length > 0);

            SaveLogCommand = new RelayCommand<object>(OnSaveLog, _ => RequestResponsePairs.Count > 0);

            NewMockFileCommand = new RelayCommand<object>(NewMockFile);
            LoadDevLogCommand = new RelayCommand<object?>(async => LoadDevLog());
            LoadMockFileCommand = new RelayCommand<object>(_ => LoadMockFile());
            StartServiceCommand = new RelayCommand<object>(_ => StartWebServer(), _ => !IsServiceRunning);
            StopServiceCommand = new RelayCommand<object>(_ => StopWebServer(), _ => IsServiceRunning);
            WindowCloseCommand = new RelayCommand<CancelEventArgs>(OnClosing);
            ResponseBodyMouseEnterCommand = new RelayCommand<RequestResponsePair>(OnResponseBodyMouseEnter);
            ResponseBodyMouseLeaveCommand = new RelayCommand<RequestResponsePair>(OnResponseBodyMouseLeave);
            ResponseBodyDoubleClickCommand = new RelayCommand<RequestResponsePair>(OnResponseBodyDoubleClick);
            CopyRequestResponsePairCommand = new RelayCommand<RequestResponsePair>(OnCopyRequestResponsePair);
            AddMockNodeCommand = new RelayCommand<MockTreeNode?>(OnAddMockNodeAction);
            EditMockNodeCommand = new RelayCommand<MockTreeNode?>(OnEditMockNodeAction);
            CopyMockNodeCommand = new RelayCommand<MockTreeNode?>(OnCopyMockNodeAction);
            PasteMockNodeCommand = new RelayCommand<MockTreeNode?>(OnPasteMockNodeAction, _ => _copiedNode != null);
            RefreshMockNodeCommand = new RelayCommand<MockTreeNode?>(OnRefreshMockNodeAction);
            RemoveMockNodeCommand = new RelayCommand<MockTreeNode?>(OnRemoveMockNodeAction);
            SaveMockNodeCommand = new RelayCommand<MockTreeNode?>(OnSaveMockNodeAction);
            ManagePropertiesCommand = new RelayCommand<MockTreeNode?>(OnManagePropertiesAction,
                node => node?.Tag is MockNode mockNode && MockTreeNode.SupportsManageProperties(mockNode));
            TreeNodeDoubleClickCommand = new RelayCommand<MockTreeNode?>(OnTreeViewItemDoubleClick);
            TreeNodeRightClickCommand = new RelayCommand<MockTreeNode?>(OnTreeNodeRightClickCommand);
            if (_startupErrors.Count > 0)
            {
                _windowService.DisplayStartupErrors(string.Join(Environment.NewLine, _startupErrors));
            }
        }

        private string AssignAppRoot()
        {
            var appRootFolder = App.Config["AppRootFolder"];
            if (!string.IsNullOrEmpty(appRootFolder) && !Directory.Exists(appRootFolder))
            {
                _startupErrors.Add($"AppRootFolder '{appRootFolder}' does not exist.");
            }
            return appRootFolder!;
        }

        private string AssignMockConfigFolder()
        {
            var mockConfigFolder = App.Config["MockConfigurationFolder"];
            if (!string.IsNullOrEmpty(mockConfigFolder) && !Directory.Exists(mockConfigFolder))
            {
                _startupErrors.Add($"MockConfigurationFolder '{mockConfigFolder}' does not exist.");
            }
            return mockConfigFolder!;
        }

        private string AssignMockFileFolder()
        {
            var mockFileFolder = App.Config["MockFileFolder"];

            if (string.IsNullOrEmpty(mockFileFolder))
            {
                _startupErrors.Add("MockFileFolder is not configured properly in appsettings.json.");
            }
            else if (Directory.Exists(mockFileFolder) == false)
            {
                _startupErrors.Add($"MockFileFolder '{mockFileFolder}' does not exist.");
            }
            return mockFileFolder!;
        }

        private string AssignBindingPort()
        {
            var bindingPortNumber = App.Config["BindingPort"] ?? string.Empty;
            if (string.IsNullOrEmpty(bindingPortNumber))
            {
                _startupErrors.Add("BindingPort is not configured properly in appsettings.json.");
            }
            return bindingPortNumber!;
        }

        private Dictionary<string, Dictionary<string, List<string>>> LoadMatchingConfig(string configFile)
        {
            var configPath = ResolveMatchingConfigPath(configFile);
            if (File.Exists(configPath))
            {
                var matchConfig = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, List<string>>>>(File.ReadAllText(configPath)) ?? [];
                var caseInsensitiveMatchConfig = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
                foreach (var key in matchConfig.Keys)
                {
                    caseInsensitiveMatchConfig[key] = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var method in matchConfig[key].Keys)
                    {
                        caseInsensitiveMatchConfig[key][method] = matchConfig[key][method];
                    }
                }
                return caseInsensitiveMatchConfig;
            }
            else
            {
                return [];
            }
        }

        private static string ResolveMatchingConfigPath(string configFile)
        {
            return Path.IsPathRooted(configFile) ? configFile : Path.Combine(AppContext.BaseDirectory, configFile);
        }

        private void SyncMockLookup()
        {
            _mockRepository.BuildRepository(RootNodes.Select(n => n.Tag as MockFileNode));
            // The tree changed (load, add, edit, paste, remove, refresh): re-apply the search
            // so new or edited mocks are shown or hidden consistently with the current search text.
            ApplySearchFilter();
        }

        private void ApplySearchFilter()
        {
            if (RootNodes == null)
            {
                return;
            }
            var text = _searchText.Trim();
            var isSearching = text.Length > 0;
            int shownMocks = 0;

            foreach (var fileNode in RootNodes)
            {
                // A file whose name matches shows all of its mocks.
                var fileMatches = isSearching && fileNode.MatchesSearch(text);
                var anyChildShown = false;
                foreach (var child in fileNode.Children)
                {
                    var match = isSearching ? child.FindSearchMatch(text) : null;
                    child.SearchMatch = match;
                    var visible = !isSearching || fileMatches || match != null;
                    child.IsVisible = visible;
                    if (isSearching && visible)
                    {
                        anyChildShown = true;
                        shownMocks++;
                    }
                }
                fileNode.IsVisible = !isSearching || fileMatches || anyChildShown;
                if (isSearching && anyChildShown)
                {
                    fileNode.IsExpanded = true;
                }
            }

            SearchSummary = !isSearching
                ? string.Empty
                : (shownMocks == 1 ? "1 matching mock" : $"{shownMocks} matching mocks")
                    + (shownMocks > 0 ? " · double-click one to see its matches highlighted" : string.Empty);
        }

        private static void DedentRequestResponse(MockNode mock)
        {
            if (mock == null) return;

            if (mock.ServiceType == ServiceType.REST)
            {
                // Request
                var reqContent = mock.Request?.RequestBody?.Content;
                if (!string.IsNullOrWhiteSpace(reqContent))
                {
                    reqContent = reqContent.Trim();
                    if (reqContent.StartsWith("{"))
                        mock.Request.RequestBody.Content = JObject.Parse(reqContent).ToString(Formatting.Indented);
                    else if (reqContent.StartsWith("["))
                        mock.Request.RequestBody.Content = JArray.Parse(reqContent).ToString(Formatting.Indented);
                }

                // Response
                var respContent = mock.Response?.ResponseBody?.Content;
                if (!string.IsNullOrWhiteSpace(respContent))
                {
                    respContent = respContent.Trim();
                    if (respContent.StartsWith("{"))
                        mock.Response.ResponseBody.Content = JObject.Parse(respContent).ToString(Formatting.Indented);
                    else if (respContent.StartsWith("["))
                        mock.Response.ResponseBody.Content = JArray.Parse(respContent).ToString(Formatting.Indented);
                }
            }
            else if (mock.ServiceType == ServiceType.SOAP)
            {
                // Request
                var reqContent = mock.Request?.RequestBody?.Content;
                if (!string.IsNullOrWhiteSpace(reqContent))
                {
                    mock.Request.RequestBody.Content = XElement.Parse(reqContent.Trim()).ToString();
                }

                // Response
                var respContent = mock.Response?.ResponseBody?.Content;
                if (!string.IsNullOrWhiteSpace(respContent))
                {
                    mock.Response.ResponseBody.Content = XElement.Parse(respContent.Trim()).ToString();
                }
            }
        }

        private async void LoadDevLog()
        {
            var filePath = _fileDialogService.OpenFile("Dev Log Files|*.txt;*.log");
            if (string.IsNullOrEmpty(filePath)) return;

            IsBusy = true;
            var mockTreeNode = await Task.Run(() =>
            {
                try
                {
                    var mockTreeNode = new MockTreeNode(new DevLogParser(AppendOutput).Parse(filePath), NodeTypes.LogFile);
                    foreach (var node in mockTreeNode.Children)
                    {
                        var mock = node.Tag as MockNode;
                        if (!_mockRepository.IsMockExist(mock.Url, mock.MethodName))
                        {
                            node.IsNew = true;
                        }
                    }
                    return mockTreeNode;
                }
                catch (Exception ex)
                {
                    AppendOutput("Parsing error: " + ex.Message);
                    return null;
                }
            });
            if (mockTreeNode != null)
            {
                RootNodes.Insert(0, mockTreeNode);
                SyncMockLookup();
            }
            else
            {
                MessageBox.Show("Parsing dev log failed. Please check the bottom log screen for details.");
            }
            IsBusy = false;
        }

        private void NewMockFile(object? parameter)
        {
            var viewModel = new NewMockFileViewModel();
            if (_windowService.OpenNewMockFileWindow(ref viewModel) == true)
            {
                var fileName = Path.Combine(_mockFileFolder, viewModel.MockFileName);
                if (File.Exists(fileName))
                {
                    MessageBox.Show("The mock file already exists.");
                    return;
                }
                MockTreeNode node = new MockTreeNode(new MockFileNode(fileName), NodeTypes.MockFile);
                node.IsDirty = true;
                int i = 0;
                for (; i < RootNodes.Count; i++)
                {
                    if (Path.GetFileName(((MockFileNode)RootNodes[i].Tag).MockFile).CompareTo(viewModel.MockFileName) < 0)
                    {
                        continue;
                    }
                    break;
                }
                if (i == RootNodes.Count)
                {
                    RootNodes.Add(node);
                }
                else
                {
                    RootNodes.Insert(i, node);
                }
            }
        }

        private void LoadMockFile()
        {
            var filePath = _fileDialogService.OpenFile("XML Files (*.xml)|*.xml");
            if (string.IsNullOrEmpty(filePath)) return;

            var mockTreeNode = new MockTreeNode(new MockFileNode(filePath)
            {
                Nodes = ParseXML(filePath)
            }, NodeTypes.MockFile);
            RootNodes.Insert(0, mockTreeNode);
            SyncMockLookup();
        }

        private void StartWebServer()
        {
            tokenSource = new CancellationTokenSource();
            tokenSource.Token.Register(() =>
            {
                if (_listener.IsListening)
                {
                    _listener.Stop();
                }
            });

            IsServiceRunning = true;
            Task.Run(async () =>
            {
                _listener.Start();
                AppendOutput($"Mock service started.\n");

                while (!tokenSource.IsCancellationRequested)
                {
                    try
                    {
                        var context = await _listener.GetContextAsync();
                        Task.Run(() => ProcessRequest(context), tokenSource.Token);
                    }
                    catch (Exception e)
                    {
                        if (e is HttpListenerException) return;
                    }
                }
            });
            if (!string.IsNullOrEmpty(_mockConfigFolder) && !string.IsNullOrEmpty(_appRootFolder))
            {
                Task.Run(() =>
                {
                    foreach (var file in Directory.GetFiles(_mockConfigFolder, "*.*", SearchOption.AllDirectories))
                    {
                        CopyIfMockFileChanged(file);
                    }
                });
            }
        }

        private void StopWebServer()
        {
            AppendOutput($"Mock service stopped.{Environment.NewLine}");
            IsServiceRunning = false;
            tokenSource?.Cancel();
        }

        private void OnSaveLog(object? parameter)
        {
            string? logFilePath = _fileDialogService.SaveFile("XML Files (*.xml)|*.xml", "MockServiceLog.xml");
            if (string.IsNullOrEmpty(logFilePath)) return;

            ObservableCollection<MockNode> nodes = new ObservableCollection<MockNode>();
            var mockFileNode = new MockFileNode(logFilePath) { Nodes = new List<MockNode>() };
            foreach (RequestResponsePair pair in RequestResponsePairs)
            {
                MockNode node = new MockNode()
                {
                    Request = new Request(),
                    Response = new Response(),
                    Url = pair.Url,
                    MethodName = pair.Method,
                    ServiceType = pair.ServiceType
                };

                node.Request.RequestBody.Content = pair.RequestBody;
                node.Response.ResponseBody.Content = pair.ResponseBody;
                node.Response.StatusCode = pair.StatusCode;
                nodes.Add(node);
            }

            var serializer = new XmlSerializer(typeof(ObservableCollection<MockNode>));
            using (var writer = new StreamWriter(logFilePath))
            {
                serializer.Serialize(writer, nodes);
            }

            MessageBox.Show("Log saved successfully.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void CopyIfMockFileChanged(string file)
        {
            string configFile, mockFile;
            if (file.StartsWith(_appRootFolder, StringComparison.OrdinalIgnoreCase))
            {
                configFile = file;
                mockFile = file.Replace(_appRootFolder, _mockConfigFolder, StringComparison.OrdinalIgnoreCase);
            }
            else if (file.StartsWith(_mockConfigFolder))
            {
                mockFile = file;
                configFile = file.Replace(_mockConfigFolder, _appRootFolder, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                return;
            }
            if (File.Exists(mockFile) && !File.GetLastWriteTime(mockFile).Equals(File.GetLastWriteTime(configFile)))
            {
                try
                {
                    File.Copy(mockFile, configFile, true);
                    AppendOutput($"Replaced {configFile} with mock config.{Environment.NewLine}");
                }
                catch (Exception ex)
                {
                    AppendOutput($"Error replacing {configFile} with mock config: {ex.Message}{Environment.NewLine}");
                }
            }
        }

        private void ProcessRequest(HttpListenerContext context)
        {
            DateTime timestamp = DateTime.Now;
            // Defaults so a failure while reading or matching the request can still be reported.
            string method = context.Request.HttpMethod;
            string requestContent = string.Empty;
            var serviceType = RequestClassifier.IsSoapContentType(context.Request.ContentType) ? ServiceType.SOAP : ServiceType.REST;
            using (var response = context.Response)
            {
                try
                {
                    requestContent = ReadRequest(context);
                    var requestServiceType = RequestClassifier.GetServiceType(method, context.Request.ContentType);
                    if (requestServiceType == null)
                    {
                        AppendOutput($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Unsupported content type '{context.Request.ContentType}' for {method} {context.Request.Url?.PathAndQuery}. " +
                            $"Only {RequestClassifier.JsonContentType} (REST) and {RequestClassifier.SoapContentType} (SOAP) requests can be mocked.{Environment.NewLine}");
                        SendResponseContent("", HttpStatusCode.UnsupportedMediaType, context, response);
                        AddRequestResponsePair(null, context, serviceType, method, requestContent, DateTime.Now.Subtract(timestamp).TotalMilliseconds, statusCode: HttpStatusCode.UnsupportedMediaType);
                        return;
                    }
                    serviceType = requestServiceType.Value;
                    MockNode? mock;
                    (mock, method) = GetMock(context, serviceType, requestContent);
                    if (mock != null)
                    {
                        SendMockResponse(mock, context, response);
                        AddRequestResponsePair(mock, context, serviceType, method, requestContent, DateTime.Now.Subtract(timestamp).TotalMilliseconds);
                    }
                    else
                    {
                        SendResponseContent("", HttpStatusCode.NotFound, context, response);
                        AddRequestResponsePair(null, context, serviceType, method, requestContent, DateTime.Now.Subtract(timestamp).TotalMilliseconds);
                    }
                }
                catch (Exception e)
                {
                    AppendOutput($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Error processing {context.Request.HttpMethod} {context.Request.Url?.PathAndQuery}:{Environment.NewLine}{e}{Environment.NewLine}");
                    try
                    {
                        SendResponseContent("", HttpStatusCode.InternalServerError, context, response);
                    }
                    catch (Exception sendException)
                    {
                        // e.g. the mock response was partially sent before the failure, so headers can no longer be changed.
                        AppendOutput($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Could not send the 500 response: {sendException.Message}{Environment.NewLine}");
                    }

                    AddRequestResponsePair(null, context, serviceType, method, requestContent, DateTime.Now.Subtract(timestamp).TotalMilliseconds, e);
                }
            }
        }

        private (MockNode?, string) GetMock(HttpListenerContext context, ServiceType serviceType, string requestContent)
        {
            string method = serviceType == ServiceType.SOAP
                ? RequestClassifier.GetSoapAction(requestContent)
                : context.Request.HttpMethod;
            string urlLower = context.Request.Url!.PathAndQuery.ToLower();
            return (_mockRepository.GetMock(serviceType, urlLower, method, requestContent), method);
        }

        private string ReadRequest(HttpListenerContext context)
        {
            using (var body = context.Request.InputStream)
            using (var reader = new StreamReader(body, context.Request.ContentEncoding))
            {
                //Get the data that was sent to us
                return FormatRequestContent(reader.ReadToEnd());
            }
        }
        private void SendResponseContent(string content, HttpStatusCode status, HttpListenerContext context, HttpListenerResponse response)
        {
            content ??= string.Empty;
            byte[] buffer = Encoding.UTF8.GetBytes(content);
            // Get a response stream and write the response to it.
            response.ContentLength64 = buffer.Length;
            response.ContentType = context.Request.ContentType;
            response.StatusCode = (int)status;
            var correlationId = context.Request.Headers.AllKeys.FirstOrDefault(h => h.Equals("X-BMO-CorrelationId", StringComparison.OrdinalIgnoreCase));
            if (correlationId != null)
            {
                response.Headers.Add(correlationId, context.Request.Headers[correlationId]);
            }
            Stream output = response.OutputStream;
            output.Write(buffer, 0, buffer.Length);
            output.Flush();
        }

        private void SendMockResponse(MockNode mock, HttpListenerContext context, HttpListenerResponse response)
        {
            if (mock != null && mock.Response != null)
            {
                if (mock.Response.Delay > 0)
                {
                    AppendOutput("Sleeping for " + mock.Response?.Delay + " seconds...");
                    Thread.Sleep(mock.Response.Delay * 1000);
                }
                SendResponseContent(mock.Response.ResponseBody.Content, mock.Response.StatusCode, context, response);
            }
        }

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        private void OnTreeNodeRightClickCommand(MockTreeNode? node)
        {
            if (node != null)
            {
                node.IsSelected = true;
            }
        }

        private void OnTreeViewItemDoubleClick(MockTreeNode? node)
        {
            if (node != null && node.NodeType == NodeTypes.MockItem)
            {
                OnEditMockNodeAction(node);
            }
        }

        private void SaveMock(MockTreeNode node)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node));
            }
            var mockFileNode = node.Tag as MockFileNode;
            if (mockFileNode != null)
            {
                var serializer = new XmlSerializer(typeof(List<MockNode>));
                using (var writer = new StreamWriter(mockFileNode.MockFile.Replace(".txt", ".xml")))
                {
                    serializer.Serialize(writer, mockFileNode.Nodes);
                }
                MessageBox.Show($"Mocks saved to {mockFileNode.MockFile}.", "Saved", MessageBoxButton.OK);
            }
            foreach (var child in node.Children)
            {
                child.IsDirty = false;
            }
            node.IsDirty = false;
        }

        private void OnAddMockNodeAction(MockTreeNode? node)
        {
            if (node != null && node.Tag is MockFileNode mockFileNode && mockFileNode != null)
            {
                var viewModel = new MockNodeEditorViewModel();
                if (_windowService.OpenMockNodeEditWindow(ref viewModel))
                {
                    try
                    {
                        var newMockNode = new MockNode()
                        {
                            ServiceType = viewModel.ServiceType,
                            MethodName = viewModel.MethodName.Trim(),
                            Url = viewModel.Url.Trim(),
                            Description = viewModel.Description,
                            IsEnabled = true,
                            Request = new Request
                            {
                                RequestBody = new Body
                                {
                                    Content = viewModel.RequestBody == null ? string.Empty : viewModel.RequestBody.Trim()
                                }
                            },
                            Response = new Response
                            {
                                ResponseBody = new Body
                                {
                                    Content = viewModel.ResponseBody == null ? string.Empty : viewModel.ResponseBody.Trim()
                                },
                                StatusCode = (HttpStatusCode)viewModel.SelectedStatusCodeOption.Code,
                                Delay = int.TryParse(viewModel.ResponseDelay, out int delay) ? delay : 0
                            }
                        };
                        mockFileNode.Nodes.Add(newMockNode);
                        node.Children.Add(new MockTreeNode(newMockNode) { Parent = node, IsDirty = true });
                        node.IsDirty = true;
                        SyncMockLookup();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Failed to add mock node: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private void OnCopyMockNodeAction(MockTreeNode? node)
        {
            if (node != null && node.Tag is MockNode mockNode && mockNode != null)
            {
                _copiedNode = mockNode;
            }
        }

        private void OnPasteMockNodeAction(MockTreeNode? node)
        {
            if (node != null && node.Tag is MockFileNode mockFileNode && mockFileNode != null && _copiedNode != null)
            {
                var mockNode = new MockNode()
                {
                    Url = _copiedNode.Url,
                    MethodName = _copiedNode.MethodName,
                    Description = _copiedNode.Description,
                    ServiceType = _copiedNode.ServiceType,
                };
                if (_copiedNode.Request != null)
                {
                    mockNode.Request = new Request();
                    mockNode.Request.RequestBody.Content = _copiedNode.Request.RequestBody.Content;
                }
                if (_copiedNode.Response != null)
                {
                    mockNode.Response = new Response();
                    mockNode.Response.ResponseBody.Content = _copiedNode.Response.ResponseBody.Content;
                    mockNode.Response.StatusCode = _copiedNode.Response.StatusCode;
                    mockNode.Response.Delay = _copiedNode.Response.Delay;
                }

                mockFileNode.Nodes.Add(mockNode);
                node.Children.Add(new MockTreeNode(mockNode) { Parent = node, IsDirty = true });
                node.IsDirty = true;
                SyncMockLookup();
                _copiedNode = null!;
            }
        }

        private void OnEditMockNodeAction(MockTreeNode? node)
        {
            if (node != null && node.Tag is MockNode mockNode && mockNode != null)
            {
                var viewModel = new MockNodeEditorViewModel
                {
                    ServiceType = mockNode.ServiceType,
                    MethodName = mockNode.MethodName,
                    Url = mockNode.Url,
                    RequestBody = mockNode.Request?.RequestBody.Content,
                    ResponseBody = mockNode.Response.ResponseBody.Content,
                    ResponseDelay = mockNode.Response.Delay.ToString(),
                    IsEnabled = mockNode.IsEnabled,
                    Description = mockNode.Description,
                    // Opened from a search: the editor highlights the matches and lets F3 step through them.
                    SearchText = node.SearchMatch != null ? _searchText.Trim() : null
                };
                viewModel.SelectedStatusCodeOption = viewModel.StatusCodeOptions.FirstOrDefault(o => o.Code == (int)mockNode.Response.StatusCode);
                if (_windowService.OpenMockNodeEditWindow(ref viewModel) == true)
                {
                    try
                    {
                        bool urlChanged = !mockNode.Url.Equals(viewModel.Url, StringComparison.OrdinalIgnoreCase);
                        mockNode.ServiceType = viewModel.ServiceType;
                        if (!mockNode.MethodName.Equals(viewModel.MethodName, StringComparison.OrdinalIgnoreCase))
                        {
                            mockNode.MethodName = viewModel.MethodName.Trim();
                            node.OnMockNodePropertyChanged(this, nameof(MockNode.MethodName));
                        }
                        if (urlChanged)
                        {
                            mockNode.Url = viewModel.Url.Trim();
                            node.OnMockNodePropertyChanged(this, nameof(MockNode.Url));
                        }

                        if (mockNode.ServiceType == ServiceType.REST && mockNode.MethodName == "GET")
                        {
                            mockNode.Request = null; // GET requests typically don't have a body
                        }
                        else
                        {
                            if (mockNode.Request == null) mockNode.Request = new Request();
                            mockNode.Request.RequestBody.Content = viewModel.RequestBody;
                        }
                        mockNode.Response.ResponseBody.Content = viewModel.ResponseBody;
                        mockNode.Response.Delay = int.TryParse(viewModel.ResponseDelay, out int delay) ? delay : 0;
                        if ((int)mockNode.Response.StatusCode != viewModel.SelectedStatusCodeOption?.Code)
                        {
                            mockNode.Response.StatusCode = (HttpStatusCode)viewModel.SelectedStatusCodeOption.Code;
                            node.OnMockNodePropertyChanged(this, nameof(Response.StatusCode));
                        }
                        mockNode.Description = viewModel.Description;
                        if (mockNode.IsEnabled != viewModel.IsEnabled)
                        {
                            mockNode.IsEnabled = viewModel.IsEnabled;
                            node.OnMockNodePropertyChanged(this, nameof(MockNode.IsEnabled));
                        }
                        if (!string.IsNullOrEmpty(mockNode.Description))
                        {
                            node.OnMockNodePropertyChanged(this, nameof(MockTreeNode.ToolTip));
                        }
                        node.IsDirty = true;
                        if (node.Parent is MockTreeNode mockFileNode)
                        {
                            mockFileNode.IsDirty = true;
                        }
                        if (urlChanged)
                        {
                            SyncMockLookup();
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Failed to update mock node: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private void OnRefreshMockNodeAction(MockTreeNode? node)
        {
            if (node != null && node.Tag is MockFileNode mockFileNode && mockFileNode != null)
            {
                if (node.IsDirty)
                {
                    var result = MessageBox.Show(
                        "You have made changes to the mockup. Do you want to discard the changes?",
                        "Confirmation", MessageBoxButton.YesNo);
                    if (result == MessageBoxResult.No) return;
                }
                var index = RootNodes.IndexOf(node);
                if (index < 0) return;

                var newMockFileNode = new MockFileNode(mockFileNode.MockFile)
                {
                    Nodes = ParseXML(mockFileNode.MockFile)
                };
                RootNodes[index] = new MockTreeNode(newMockFileNode, NodeTypes.MockFile);
                SyncMockLookup();
            }
        }

        private void OnRemoveMockNodeAction(MockTreeNode? node)
        {
            if (node != null)
            {
                if (node.Tag is MockFileNode mockFileNode && mockFileNode != null)
                {
                    if (node.IsDirty)
                    {
                        var result = MessageBox.Show(
                            "You have made changes to the mockup. Do you want to discard the changes?",
                            "Confirmation", MessageBoxButton.YesNo);
                        if (result == MessageBoxResult.No)
                        {
                            return;
                        }
                    }
                    RootNodes.Remove(node);
                    SyncMockLookup();
                }
                else if (node.Tag is MockNode mockNode && mockNode != null)
                {
                    var fileTreeNode = node.Parent;
                    if (fileTreeNode != null)
                    {
                        var fileNode = fileTreeNode.Tag as MockFileNode;
                        if (fileNode != null)
                            fileNode.Nodes.Remove(mockNode);

                        fileTreeNode.IsDirty = true;
                        fileTreeNode.Children.Remove(node);
                        SyncMockLookup();
                    }
                }
            }
        }

        private void OnManagePropertiesAction(MockTreeNode? node)
        {
            if (node == null || node.Tag is not MockNode mockNode) return;

            if (string.IsNullOrWhiteSpace(mockNode.Request?.RequestBody?.Content))
            {
                MessageBox.Show("This request does not have a body to manage properties for.", "No Properties", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var isSoap = mockNode.ServiceType == ServiceType.SOAP;
            var matchConfig = isSoap ? _soapMatchConfig : _restMatchConfig;
            var configFile = isSoap ? SoapServiceMatchingConfigFile : RestServiceMatchingConfigFile;

            List<string> existingPaths = [];
            if (matchConfig.TryGetValue(mockNode.Url, out var existingMethods) &&
                existingMethods.TryGetValue(mockNode.MethodName, out var savedPaths))
            {
                existingPaths = savedPaths;
            }

            var viewModel = new PropertyManagerViewModel(mockNode, existingPaths);
            if (!viewModel.HasProperties)
            {
                MessageBox.Show(isSoap
                        ? "The SOAP request body doesn't contain a recognizable <soap:Body> payload, so there are no properties to manage."
                        : "The request body is not a JSON object, so there are no properties to manage.",
                    "No Properties", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_windowService.OpenPropertyManagerWindow(ref viewModel))
            {
                if (!matchConfig.TryGetValue(mockNode.Url, out var methods))
                {
                    methods = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    matchConfig[mockNode.Url] = methods;
                }
                methods[mockNode.MethodName] = viewModel.SelectedPaths;

                SaveMatchingConfig(configFile, matchConfig);
                SyncMockLookup();

                MessageBox.Show("Matching properties updated.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void SaveMatchingConfig(string configFile, Dictionary<string, Dictionary<string, List<string>>> config)
        {
            var configPath = ResolveMatchingConfigPath(configFile);
            try
            {
                var json = JsonConvert.SerializeObject(config, Formatting.Indented);
                File.WriteAllText(configPath, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save '{configPath}':\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSaveMockNodeAction(MockTreeNode? node)
        {
            if (node != null)
            {
                if (!node.IsDirty)
                {
                    MessageBox.Show("There is no changes to save.", "Warning");
                    return;
                }
                SaveMock(node);
            }
        }

        public void AppendOutput(string message)
        {
            // Called from request-processing threads as well as the UI thread.
            lock (_logOutput)
            {
                _logOutput.Append(message);
            }
            OnPropertyChanged(nameof(LogOutput));
        }

        public void AddRequestResponsePair(MockNode? node, HttpListenerContext context, ServiceType serviceType, string method, string requestContent, double responseTime, Exception? ex = null, HttpStatusCode? statusCode = null)
        {
            string requestBody = requestContent;
            string responseBody = node?.Response?.ResponseBody?.Content ?? string.Empty;

            var pair = new RequestResponsePair
            {
                Method = method,
                Url = context.Request.Url.PathAndQuery,
                ServiceType = serviceType,
                ResponseTimeInMs = (long)responseTime,
                Headers = [context.Request.Headers],
                RequestBody = requestContent,
                ResponseBody = responseBody,
                MockNodeSource = node
            };
            if (node == null || node.Response == null)
            {
                if (ex == null)
                {
                    pair.StatusCode = statusCode ?? HttpStatusCode.NotFound;
                }
                else
                {
                    pair.StatusCode = HttpStatusCode.InternalServerError;
                    pair.ResponseBody = ex.Message;
                }
            }
            else
            {
                pair.StatusCode = node.Response.StatusCode;
            }
            pair.CanReplayInQA = serviceType == ServiceType.REST && !string.IsNullOrEmpty(_qaHost) && !string.IsNullOrEmpty(_qaCredential);
            _windowService.DispatcherInvoke(() =>
            {
                RequestResponsePairs.Add(pair);
            });

            OnPropertyChanged(nameof(RequestResponsePairs));
        }

        private List<MockNode> ParseXML(string filepath)
        {
            var serializer = new XmlSerializer(typeof(List<MockNode>));
            List<MockNode> nodes;
            try
            {

                using (var xml = File.OpenRead(filepath))
                {
                    nodes = (List<MockNode>)serializer.Deserialize(xml);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load mock file '{filepath}':\n{ex.Message}", "File Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return new List<MockNode>();
            }

            // Dedent and assign ContentObject for each node's request and response body
            foreach (var mockNode in nodes)
            {
                try
                {
                    DedentRequestResponse(mockNode);

                    if (!string.IsNullOrWhiteSpace(mockNode.Request?.RequestBody?.Content))
                    {
                        var content = mockNode.Request.RequestBody.Content.Trim();
                        if (mockNode.ServiceType == ServiceType.REST)
                        {
                            if (!mockNode.MethodName.Equals("GET", StringComparison.OrdinalIgnoreCase))
                            {
                                try { mockNode.Request.RequestBody.ContentObject = JToken.Parse(content); }
                                catch (Exception ex)
                                {
                                    AppendOutput($"Cannot parse REST JSON request content: {content}: {ex.Message}");
                                }
                            }
                        }
                        else if (mockNode.ServiceType == ServiceType.SOAP)
                        {
                            try { mockNode.Request.RequestBody.ContentObject = XElement.Parse(content); }
                            catch (Exception ex)
                            {
                                AppendOutput($"Cannot parse SOAP XML request content: {content}: {ex.Message}");
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(mockNode.Response?.ResponseBody?.Content))
                    {
                        var content = mockNode.Response.ResponseBody.Content.Trim();
                        if (mockNode.ServiceType == ServiceType.REST)
                        {
                            try { mockNode.Response.ResponseBody.ContentObject = JToken.Parse(content); }
                            catch (Exception ex)
                            {
                                AppendOutput($"Cannot parse REST JSON request content: {content}: {ex.Message}");
                            }
                        }
                        else if (mockNode.ServiceType == ServiceType.SOAP)
                        {
                            try { mockNode.Response.ResponseBody.ContentObject = XElement.Parse(content); }
                            catch (Exception ex)
                            {
                                AppendOutput($"Cannot parse SOAP XML request content: {content}: {ex.Message}");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error processing mock node in '{filepath}':\n{ex.Message}", "MockNode Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            return nodes;
        }

        private void OnClosing(CancelEventArgs? e)
        {
            if (e != null)
            {
                if (RootNodes != null && RootNodes.Any(n => n.IsDirty))
                {
                    if (!_windowService.ConfirmCloseWithUnsavedChanges())
                    {
                        e.Cancel = true; // Cancel the close operation
                        return; // User chose not to close
                    }
                }
            }

            _windowService.Shutdown();
        }

        private void OnResponseBodyMouseEnter(RequestResponsePair? pair)
        {
            if (pair == null) return;
            pair.MockTreeNodeSource = FindTreeNode(pair?.MockNodeSource);
            if (pair.MockTreeNodeSource != null)
            {
                pair.MockTreeNodeSource.IsHovered = true;
                pair.MockTreeNodeSource.UpdateAncestorStates();
            }
        }

        private void OnResponseBodyMouseLeave(RequestResponsePair? pair)
        {
            if (pair == null || pair.MockTreeNodeSource == null) return;

            pair.MockTreeNodeSource.IsHovered = false;
            pair.MockTreeNodeSource.UpdateAncestorStates();
        }
        private void OnResponseBodyDoubleClick(RequestResponsePair? pair)
        {
            if (pair == null || pair.MockTreeNodeSource == null) return;

            pair.MockTreeNodeSource = FindTreeNode(pair?.MockNodeSource);
            if (pair?.MockTreeNodeSource != null)
            {
                OnEditMockNodeAction(pair?.MockTreeNodeSource);
            }
        }

        private void OnCopyRequestResponsePair(RequestResponsePair? pair)
        {
            if (pair == null) return;
            MockNode node = new MockNode()
            {
                Request = new Request(),
                Response = new Response(),
                Url = pair.Url,
                MethodName = pair.Method,
                ServiceType = pair.ServiceType
            };
            if (pair.RequestBody != null)
            {
                node.Request.RequestBody.Content = pair.RequestBody;
            }
            if (pair.ResponseBody != null)
            {
                node.Response.ResponseBody.Content = pair.ResponseBody;
            }
            node.Response.StatusCode = pair.StatusCode;
            _copiedNode = node;
        }

        private MockTreeNode? FindTreeNode(MockNode? node)
        {
            if (node == null) return null;
            foreach (var root in RootNodes)
            {
                foreach (var child in root.Children)
                {
                    if (child.Tag == node)
                        return child;
                }
            }
            return null;
        }

        private string FormatRequestContent(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return string.Empty;

            content = content.Trim();

            try
            {
                if (content.StartsWith("{") || content.StartsWith("["))
                {
                    // JSON
                    var parsed = Newtonsoft.Json.Linq.JToken.Parse(content);
                    return parsed.ToString(Newtonsoft.Json.Formatting.Indented);
                }
                else if (content.StartsWith("<"))
                {
                    // XML
                    var parsed = System.Xml.Linq.XElement.Parse(content);
                    return parsed.ToString();
                }
            }
            catch
            {
                // If parsing fails, return original content
            }

            return content;
        }
    }
}