using GameHub.Components;
using ImposterGame.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Radzen;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddRadzenComponents();
builder.Services.AddScoped<LocalizationService>();
builder.Services.AddScoped<AudioHapticService>();
builder.Services.AddScoped<WordService>();
builder.Services.AddScoped<GameService>();

await builder.Build().RunAsync();
