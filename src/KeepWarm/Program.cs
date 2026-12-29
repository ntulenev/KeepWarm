using KeepWarm.Hosting;
using KeepWarm.Security;

if (Credentials.Run(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
Composition.Register(builder);
var app = builder.Build();
Composition.Configure(app);
app.Run();
