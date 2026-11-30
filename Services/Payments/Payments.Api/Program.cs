var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddWearcastAuthentication();   // Лаб. 09: JWT (Auth Service, IdentityServer, Keycloak) + permission-політики

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.MapDefaultEndpoints();

app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
