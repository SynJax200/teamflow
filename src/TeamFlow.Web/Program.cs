using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using MudBlazor.Services;
using TeamFlow.Web;
using TeamFlow.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var js = builder.Services.BuildServiceProvider().GetRequiredService<IJSRuntime>();
var runtime = await js.InvokeAsync<RuntimeConfig>("teamFlowInterop.readConfig");
var origin = await js.InvokeAsync<string>("teamFlowInterop.getOrigin");
var originUri = new Uri(origin);
var apiBaseUrl = ResolveUrl(string.IsNullOrWhiteSpace(runtime.ApiBaseUrl) ? "/api/" : runtime.ApiBaseUrl, originUri);
var hubUrl = ResolveUrl(string.IsNullOrWhiteSpace(runtime.HubUrl) ? "/hubs/board" : runtime.HubUrl, originUri);

builder.Services.AddScoped(sp =>
{
    return new HttpClient { BaseAddress = apiBaseUrl };
});
builder.Services.AddScoped<SessionState>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<SessionState>());
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<ApiClient>();
builder.Services.AddSingleton(new WebRuntimeOptions(builder.HostEnvironment.IsDevelopment()));
builder.Services.AddSingleton(new BoardRealtimeOptions(hubUrl.ToString()));
builder.Services.AddSingleton<BoardRealtimeClient>();
builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomRight;
    config.SnackbarConfiguration.VisibleStateDuration = 5000;
});

await builder.Build().RunAsync();

static Uri ResolveUrl(string value, Uri origin) =>
    Uri.TryCreate(value, UriKind.Absolute, out var absolute) &&
    (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps)
        ? absolute
        : new Uri(origin, value);

public sealed record RuntimeConfig(string ApiBaseUrl, string HubUrl);
public sealed record WebRuntimeOptions(bool IsDevelopment);
public sealed record BoardRealtimeOptions(string HubUrl);
