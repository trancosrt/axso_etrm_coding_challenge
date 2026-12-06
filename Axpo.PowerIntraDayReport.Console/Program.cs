using Axpo.PowerIntraDayReport.Worker.Extensions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "AxpoPowerIntraDayReport";
});

builder.Services.AddWorker(builder.Configuration);

using var host = builder.Build();

try
{
    await host.RunAsync();
}
catch (Exception ex)
{
    var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Application");
    logger.LogCritical(ex, "The report application stopped unexpectedly.");
    throw;
}
