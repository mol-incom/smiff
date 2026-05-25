using Smiff.Api;
using Smiff.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<SessionStore>();
// Other services wired in Task 17 when CLI bootstrap is in place.

var app = builder.Build();
app.UseStaticFiles();
app.MapRazorComponents<Smiff.Web.App>().AddInteractiveServerRenderMode();
BlobEndpoint.Map(app);
app.Run();
