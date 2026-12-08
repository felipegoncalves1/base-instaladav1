using Techub.BaseInstalada.Api.Hosting;
using Techub.BaseInstalada.Data;
using Techub.Core.Api;
using Techub.Core.Api.Http;

var builder = WebApplication.CreateBuilder(args);
builder.ConfigureBaseInstaladaHost();
builder.Services.AddBaseInstaladaApi(builder.Configuration, builder.Environment);

var app = builder.Build();

// Migrations na subida só quando pedido (o banco de produção nasce do script revisado; ver README).
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
    await app.Services.ApplyMigrationsAsync();

app.UseTechubApi(); // correlação, erros no envelope, 404 "Rota não encontrada.", cabeçalhos de segurança, Content-Type
app.UseCors(ApiHostingExtensions.CorsPolicy);
app.UseTechubRateLimit(); // limite de requisições do Node (/api/v1 e as rotas públicas de autenticação)
app.UseLocalidadesRetiradas(); // CLI-07: depois da conversão das Localidades, /api/v1/localidades não existe mais (404)
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Visível para os testes de integração (WebApplicationFactory<Program>).
public partial class Program;
