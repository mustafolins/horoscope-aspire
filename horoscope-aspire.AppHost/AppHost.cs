var builder = DistributedApplication.CreateBuilder(args);

var isContinuousIntegration = string.Equals(
    Environment.GetEnvironmentVariable("CI"),
    "true",
    StringComparison.OrdinalIgnoreCase);

Action<Aspire.Hosting.ProjectResourceOptions> configureProjectLaunchProfile = options =>
{
    if (isContinuousIntegration)
    {
        options.LaunchProfileName = "http";
    }
};

var horoscopeService = builder.AddUvicornApp(
        name: "horoscopeservice",
        appDirectory: "../horoscope-aspire.HoroscopeService",
        app: "main:app")
    .WithUv()
    .WithHttpEndpoint(env: "PORT")
    .WithEnvironment("UVICORN_HOST", "0.0.0.0")
    .WithEnvironment("UVICORN_WORKERS", "1")
    .WithEnvironment("HOROSCOPE_DEVICE", "auto")
    .WithEnvironment(
        "HF_HOME",
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "horoscope-aspire",
            "models",
            "huggingface"))
    .WithHttpHealthCheck("/health");

builder.AddProject<Projects.horoscope_aspire_Web>("webfrontend", configureProjectLaunchProfile)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(horoscopeService)
    .WaitFor(horoscopeService);

builder.Build().Run();
