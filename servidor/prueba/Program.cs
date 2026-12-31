// Servidor de prueba: muestra el juego de la carpeta "juego" con el modo online prendido.
// Uso, desde la carpeta del proyecto: dotnet run --project servidor/prueba
var b = WebApplication.CreateBuilder(args);
b.Services.AddSignalR();
// Las decoraciones quedan en servidor/prueba/sala-guardada.json. Para empezar de cero, borrarlo con el servidor cerrado
var guardada = Environment.GetEnvironmentVariable("SALA") ?? Path.Combine(b.Environment.ContentRootPath, "sala-guardada.json");
b.Services.AddSingleton<SalaDeCine.IGuardarSala>(new SalaDeCine.GuardarEnArchivo(guardada));
var app = b.Build();
var juego = Path.GetFullPath(Path.Combine(b.Environment.ContentRootPath, "..", "..", "juego"));
app.MapHub<SalaDeCine.JuegoHub>("/juegoHub");
app.MapGet("/", async () => Results.Content((await File.ReadAllTextAsync(Path.Combine(juego, "index.html"))).Replace("enLinea:''", "enLinea:'/juegoHub'"), "text/html; charset=utf-8"));
app.MapGet("/sinopsis.json", () => Results.File(Path.Combine(juego, "sinopsis.json"), "application/json"));
app.Run("http://localhost:" + (Environment.GetEnvironmentVariable("PORT") ?? "5080"));
