var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/", () => "smiff is alive");
app.Run();
