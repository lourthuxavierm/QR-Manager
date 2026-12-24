using QrManager.API.Startup;

LocalEnvironmentFile.Load();

var builder = WebApplication.CreateBuilder(args);
builder.AddQrManagerApi();

var app = builder.Build();
await DatabaseStartup.MigrateIfConfiguredAsync(app);
// Demo sign-in with a password from env.development: Development only.
if (app.Environment.IsDevelopment()) await DevelopmentSeeder.SeedAsync(app);

app.UseQrManagerPipeline();
app.Run();
