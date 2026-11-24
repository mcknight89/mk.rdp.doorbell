using mk.rdp.doorbell.core;
using mk.rdp.doorbell.service;

var builder = Host.CreateApplicationBuilder(args);

var settings = builder.Configuration.GetSection("Gateway").Get<GatewaySettings>() ?? new GatewaySettings();

builder.Services.AddWindowsService(x => x.ServiceName = "RDP Doorbell");
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(new AccessLog(settings.AccessLogPath));
builder.Services.AddSingleton(builder.Configuration.GetSection("FakeApprover").Get<FakeApproverSettings>() ?? new FakeApproverSettings());
builder.Services.AddSingleton<IApprover, FakeApprover>();
builder.Services.AddSingleton<Gateway>();
builder.Services.AddHostedService<GatewayService>();

builder.Build().Run();
