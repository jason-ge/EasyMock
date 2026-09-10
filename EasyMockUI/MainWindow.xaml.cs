using MahApps.Metro.Controls;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using System.IO;
using System.Net;

namespace EasyMock.UI
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : MetroWindow
    {
        public MainWindow()
        {
            InitializeComponent();

            Task.Run(() => StartWebServer());

            DataContext = App.ServiceProvider.GetRequiredService<MainWindowViewModel>();
        }
        /// <summary>
        /// Create a web host to host Kestrel web server and start to serve the static content at /HttpBridge
        /// </summary>
        private static void StartWebServer()
        {
            var builder = WebHost.CreateDefaultBuilder();
            var app = builder
                .UseKestrel(options => options.Listen(IPAddress.Parse("127.0.0.1"), 8888))
                .UseContentRoot(Directory.GetCurrentDirectory())
                .UseWebRoot(Path.Combine(Directory.GetCurrentDirectory(), "web"))
                .ConfigureServices(services =>
                {
                    services.AddControllers();
                    services.AddAuthorization();
                })
                .Configure(app =>
                {
                    app.UseStaticFiles(new StaticFileOptions()
                    {
                        FileProvider = new PhysicalFileProvider(Path.Combine(Directory.GetCurrentDirectory(), "web")),
                        RequestPath = "/web"
                    });
                    app.UseRouting();
                    app.UseCors(builder =>
                    {
                        builder.AllowAnyOrigin()
                                .AllowAnyMethod()
                                .AllowAnyHeader();
                    });

                    app.UseAuthorization();

                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapControllers();
                    });
                })
                .Build();
            app.Run();
        }
    }
}
