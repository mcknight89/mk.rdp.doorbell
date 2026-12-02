using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    public static class DoorbellHost
    {
        public static void Run()
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Logging.AddFilter("Microsoft", LogLevel.Warning);

            var live = new LiveSettings(DoorbellSettings.Load(AppPaths.Settings));

            DataFolder.Lock();

            try
            {
                DoorbellSettings.MarkServiceWanted(AppPaths.Settings);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
            }

            // prompts wait as long as they need to; list downloads shouldn't
            var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var downloads = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            downloads.DefaultRequestHeaders.UserAgent.ParseAdd("RDP-Doorbell");
            var blocklists = new Blocklists(AppPaths.Blocklists, downloads);

            builder.Services.AddWindowsService(x => x.ServiceName = AppPaths.Name);
            builder.Services.AddSingleton(live);
            builder.Services.AddSingleton(new AccessLog(AppPaths.AccessLog));
            builder.Services.AddSingleton<IAsker>(new PeopleAsker(live, http));
            builder.Services.AddSingleton(blocklists);
            builder.Services.AddSingleton<IBlocklist>(blocklists);
            builder.Services.AddSingleton<ActiveSessions>();
            builder.Services.AddSingleton(new RememberedApprovals(AppPaths.Approvals));
            builder.Services.AddSingleton<Gateway>();
            builder.Services.AddSingleton(x => new UdpRelay(live, x.GetRequiredService<Gateway>().IsConnected, x.GetRequiredService<ILogger<UdpRelay>>()));
            builder.Services.AddHostedService<GatewayService>();
            builder.Services.AddHostedService<BlocklistService>();
            builder.Services.AddHostedService<SettingsWatcher>();
            builder.Services.AddHostedService<SessionsWriter>();

            builder.Build().Run();
        }
    }
}
