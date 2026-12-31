// La sala compartida y permanente: quiénes están caminando y las decoraciones que puso cada persona.
// Va junto con JuegoHub.cs, que es la otra mitad de la misma clase.
//
// GUARDADO: las decoraciones se guardan a través de IGuardarSala. Si no se registra ninguna, quedan en memoria y se
// pierden al reiniciar. Para usar la base de datos, hacer una clase que cumpla la interfaz y registrarla en Program.cs:
//     builder.Services.AddScoped<SalaDeCine.IGuardarSala, MiGuardado>();
// La sala se lee una sola vez, cuando entra la primera persona, y todos tienen que estar en la misma instancia.
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;

namespace SalaDeCine
{
    public class Decoracion
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("k")] public string Tipo { get; set; } = "";       // cuál es: planta, cuadro, lampara...
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("y")] public double Y { get; set; }
        [JsonPropertyName("z")] public double Z { get; set; }
        [JsonPropertyName("r")] public double Giro { get; set; }
        [JsonPropertyName("d")] public string? Dato { get; set; }            // en un cuadro, el número de la peli
        [JsonPropertyName("n")] public string Nombre { get; set; } = "";     // quién la puso
        [JsonPropertyName("du")] public string Dueno { get; set; } = "";     // hash del usuario, para contar cuántas puso. Se guarda, pero no se manda a los demás
        [JsonPropertyName("t")] public long Cuando { get; set; }             // milisegundos desde 1970
        public Decoracion Copia() => (Decoracion)MemberwiseClone();
        public Decoracion Publica() { var d = Copia(); d.Dueno = ""; return d; }
    }

    public interface IGuardarSala
    {
        Task<List<Decoracion>> Traer();
        Task Guardar(Decoracion d);   // agrega, o reemplaza la que tenga el mismo Id
        Task Sacar(string id);
        // La función en curso (propuestas y votos), como un solo texto. Si no se implementan, se pierde al reiniciar
        Task<string?> TraerFuncion() => Task.FromResult<string?>(null);
        Task GuardarFuncion(string texto) => Task.CompletedTask;
    }

    public class GuardarEnMemoria : IGuardarSala
    {
        public static readonly GuardarEnMemoria Unica = new();
        public Task<List<Decoracion>> Traer() => Task.FromResult(new List<Decoracion>());
        public Task Guardar(Decoracion d) => Task.CompletedTask;
        public Task Sacar(string id) => Task.CompletedTask;
    }

    // Para probar en una compu: todo en un archivo JSON
    public class GuardarEnArchivo : IGuardarSala
    {
        readonly string ruta;
        Dictionary<string, Decoracion>? todo;
        public GuardarEnArchivo(string ruta) => this.ruta = ruta;

        async Task<Dictionary<string, Decoracion>> Leer() => todo ??= File.Exists(ruta)
            ? (JsonSerializer.Deserialize<List<Decoracion>>(await File.ReadAllTextAsync(ruta)) ?? new()).ToDictionary(d => d.Id)
            : new();

        async Task Escribir(Dictionary<string, Decoracion> nuevo)
        {
            // Se escribe aparte y se cambia de una: un corte a la mitad no rompe lo guardado
            await File.WriteAllTextAsync(ruta + ".nuevo", JsonSerializer.Serialize(nuevo.Values));
            File.Move(ruta + ".nuevo", ruta, true);
            todo = nuevo;
        }

        public async Task<List<Decoracion>> Traer() => (await Leer()).Values.Select(d => d.Copia()).ToList();
        public async Task Guardar(Decoracion d) => await Escribir(new(await Leer()) { [d.Id] = d.Copia() });
        public async Task Sacar(string id) { var n = new Dictionary<string, Decoracion>(await Leer()); n.Remove(id); await Escribir(n); }
        public async Task<string?> TraerFuncion() => File.Exists(ruta + ".funcion") ? await File.ReadAllTextAsync(ruta + ".funcion") : null;
        public async Task GuardarFuncion(string texto)
        {
            await File.WriteAllTextAsync(ruta + ".funcion.nuevo", texto);
            File.Move(ruta + ".funcion.nuevo", ruta + ".funcion", true);
        }
    }

    // Personaje, color, sombrero y balde
    public class Apariencia
    {
        [JsonPropertyName("per")] public string? Personaje { get; set; }
        [JsonPropertyName("col")] public string? Color { get; set; }
        [JsonPropertyName("som")] public string? Sombrero { get; set; }
        [JsonPropertyName("bal")] public string? Balde { get; set; }
    }

    public class Caminante
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("n")] public string Nombre { get; set; } = "";
        [JsonPropertyName("ap")] public Apariencia Ap { get; set; } = new();
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("y")] public double Y { get; set; }
        [JsonPropertyName("z")] public double Z { get; set; }
        [JsonPropertyName("r")] public double Giro { get; set; }
        [JsonPropertyName("f")] public int Como { get; set; } = 4;           // 1: lleva el balde, 2: está en el aire, 4: no se ve
        [JsonIgnore] public string Dueno { get; set; } = "";
        public Caminante Copia() => (Caminante)MemberwiseClone();
    }

    public class Cambio
    {
        [JsonPropertyName("c")] public int Numero { get; set; }
        [JsonPropertyName("n")] public string Nombre { get; set; } = "";
        [JsonPropertyName("q")] public string Que { get; set; } = "";        // puso, movió, sacó o deshizo
        [JsonPropertyName("k")] public string Tipo { get; set; } = "";
        [JsonPropertyName("t")] public long Cuando { get; set; }
        [JsonPropertyName("ya")] public bool Deshecho { get; set; }
        [JsonIgnore] public string Id { get; set; } = "";
        [JsonIgnore] public Decoracion? Antes { get; set; }
        public Cambio Copia() => (Cambio)MemberwiseClone();
    }

    public class Mundo
    {
        [JsonPropertyName("error")] public string? Error { get; set; }
        [JsonPropertyName("yo")] public string? Yo { get; set; }
        [JsonPropertyName("gente")] public List<Caminante>? Gente { get; set; }
        [JsonPropertyName("deco")] public List<Decoracion>? Deco { get; set; }
        [JsonPropertyName("cambios")] public List<Cambio>? Cambios { get; set; }
        [JsonPropertyName("funcion")] public Estado? Funcion { get; set; }
        public static Mundo Mal(string e) => new() { Error = e };
    }

    public partial class JuegoHub
    {
        const int MaxCaminantes = 24, MaxDecoraciones = 300, MaxPorPersona = 40, MaxCambios = 60;
        const string Grupo = "sala-de-cine-mundo";

        // Puertas y pasillos que tienen que quedar libres: x0, x1, z0, z1. Son las mismas que ZONAS en juego/index.html
        static readonly double[][] Libres =
        {
            new[] { -1.15, 1.15, -12.4, 0 }, new[] { -8.8, -5.9, -9.5, -7.5 }, new[] { 6.1, 9.2, -2.55, -.55 }, new[] { 3.1, 4.3, -7.7, -2.6 },
            new[] { -5.95, -3.45, -2.2, -.7 }, new[] { 3.5, 5.9, -1.8, -.5 }, new[] { -2.9, -1.1, -9.1, -7.9 }
        };

        // Las decoraciones que existen: las mismas que DECOS en juego/index.html. Si se suma una allá, sumarla acá
        static readonly HashSet<string> Tipos = new()
        {
            "planta", "cactus", "cuadro", "alfombra", "puf", "lampara", "globos", "mesita", "parlante",
            "luna", "corazon", "estrella", "claqueta", "gato", "pochoclo", "camara", "premio"
        };

        static readonly SemaphoreSlim Turno = new(1, 1); // un cambio de decoración por vez, guardado incluido
        static readonly object Traba = new();            // cuida las listas de abajo
        static readonly Dictionary<string, Caminante> Caminantes = new();
        static readonly Dictionary<string, Decoracion> Decoraciones = new();
        static readonly List<Cambio> Cambios = new();
        static bool leida;
        static int numero;

        readonly IGuardarSala guardado;
        public JuegoHub(IServiceProvider servicios) => guardado = servicios.GetService(typeof(IGuardarSala)) as IGuardarSala ?? GuardarEnMemoria.Unica;

        static long Ahora() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        static bool Sirve(double n, double min, double max) => !double.IsNaN(n) && n >= min && n <= max;
        static string Corto(string? s, int max) => new((s ?? "").Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9').Take(max).ToArray());
        static Apariencia Limpia(Apariencia? a) => new() { Personaje = Corto(a?.Personaje, 12), Color = Corto(a?.Color, 12), Sombrero = Corto(a?.Sombrero, 12), Balde = Corto(a?.Balde, 12) };

        // Quién es: el usuario de la página si inició sesión y, si no, el secreto que guarda su navegador
        string? Identidad(string? clave)
        {
            var u = Context.UserIdentifier;
            var t = !string.IsNullOrEmpty(u) ? "u:" + u : clave is { Length: >= 16 and <= 80 } ? "c:" + clave : null;
            if (t == null) return null;
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(t))).Substring(0, 32);
        }

        Caminante? Caminando() { lock (Traba) return Caminantes.TryGetValue(Context.ConnectionId, out var c) ? c : null; }

        // Para no llenar el servidor: tantos pedidos cada tantos segundos por conexión
        bool Apurado(string que, int max, int segundos)
        {
            if (!(Context.Items.TryGetValue(que, out var o) && o is Queue<DateTime> q)) Context.Items[que] = q = new Queue<DateTime>();
            var ya = DateTime.UtcNow;
            while (q.Count > 0 && ya - q.Peek() > TimeSpan.FromSeconds(segundos)) q.Dequeue();
            if (q.Count >= max) return true;
            q.Enqueue(ya);
            return false;
        }

        // Entrar a la sala compartida. clave: un secreto que guarda cada navegador para reconocer a la persona.
        // Si el servidor tiene inicio de sesión y la conexión llega con usuario, vale el usuario
        public async Task<Mundo> Pasar(string? nombre, string? clave, Apariencia? ap)
        {
            var quien = Identidad(clave);
            if (quien == null) return Mundo.Mal("Falta la clave.");
            if (!await LeerFuncion()) return Mundo.Mal("No se pudo leer la función guardada.");
            await Turno.WaitAsync();
            try
            {
                if (!leida)
                {
                    List<Decoracion> l;
                    try { l = await guardado.Traer(); }
                    catch (Exception e) { Console.Error.WriteLine("Sala de cine: no se pudo leer la sala. " + e); return Mundo.Mal("No se pudo leer la sala guardada."); }
                    lock (Traba) { Decoraciones.Clear(); foreach (var d in l) Decoraciones[d.Id] = d; }
                    leida = true;
                }
            }
            finally { Turno.Release(); }
            var yo = new Caminante { Id = Azar(8), Nombre = Nombre(nombre), Ap = Limpia(ap), Dueno = quien };
            await Groups.AddToGroupAsync(Context.ConnectionId, Grupo);
            Mundo r;
            var llena = false;
            var funcion = FuncionDeHoy();
            lock (Traba)
            {
                Caminantes.Remove(Context.ConnectionId, out var antes);
                if (antes != null) yo.Id = antes.Id;
                llena = Caminantes.Count >= MaxCaminantes;
                r = new Mundo { Yo = yo.Id, Funcion = funcion, Gente = Caminantes.Values.Select(c => c.Copia()).ToList(), Deco = Decoraciones.Values.Select(d => d.Publica()).ToList(), Cambios = Cambios.Select(c => c.Copia()).ToList() };
                if (!llena) Caminantes[Context.ConnectionId] = yo;
            }
            if (llena) { await Groups.RemoveFromGroupAsync(Context.ConnectionId, Grupo); return Mundo.Mal("La sala está llena. Probá en un rato."); }
            await Clients.OthersInGroup(Grupo).SendAsync("Entro", yo.Copia());
            return r;
        }

        public async Task Soy(string? nombre, Apariencia? ap)
        {
            var yo = Caminando();
            if (yo == null || Apurado("soy", 10, 10)) return;
            Caminante c;
            lock (Traba) { yo.Nombre = Nombre(nombre); yo.Ap = Limpia(ap); c = yo.Copia(); }
            await Clients.OthersInGroup(Grupo).SendAsync("Entro", c);
        }

        public async Task Mover(double x, double y, double z, double giro, int como)
        {
            var yo = Caminando();
            if (yo == null || !Sirve(x, -30, 80) || !Sirve(y, -5, 8) || !Sirve(z, -30, 5) || !Sirve(giro, -1e4, 1e4) || Apurado("mover", 30, 2)) return;
            lock (Traba) { yo.X = x; yo.Y = y; yo.Z = z; yo.Giro = giro; yo.Como = como & 7; }
            await Clients.OthersInGroup(Grupo).SendAsync("Paso", yo.Id, x, y, z, giro, como & 7);
        }

        // Guarda primero y avisa después: si la base falla, nadie ve un cambio que no quedó
        async Task<Mundo> Aplicar(Caminante yo, string que, string id, Decoracion? nueva, Decoracion? antes)
        {
            try { if (nueva != null) await guardado.Guardar(nueva.Copia()); else await guardado.Sacar(id); }
            catch (Exception e) { Console.Error.WriteLine("Sala de cine: no se pudo guardar. " + e); return Mundo.Mal("No se pudo guardar. Probá de nuevo."); }
            Cambio c;
            lock (Traba)
            {
                if (nueva != null) Decoraciones[id] = nueva; else Decoraciones.Remove(id);
                c = new Cambio { Numero = ++numero, Nombre = yo.Nombre, Que = que, Tipo = (nueva ?? antes)?.Tipo ?? "", Cuando = Ahora(), Id = id, Antes = antes };
                Cambios.Add(c);
                if (Cambios.Count > MaxCambios) Cambios.RemoveAt(0);
                c = c.Copia();
            }
            if (nueva != null) await Clients.Group(Grupo).SendAsync("Deco", nueva.Publica(), c);
            else await Clients.Group(Grupo).SendAsync("DecoFuera", id, c);
            return new Mundo();
        }

        async Task<Mundo> ConTurno(Func<Caminante, Task<Mundo>> hacer)
        {
            var yo = Caminando();
            if (yo == null) return Mundo.Mal("No estás en la sala.");
            if (yo.Nombre == "") return Mundo.Mal("Falta tu nombre.");
            if (Apurado("deco", 20, 10)) return Mundo.Mal("Vas muy rápido. Esperá unos segundos.");
            await Turno.WaitAsync();
            try { return await hacer(yo); }
            finally { Turno.Release(); }
        }

        // Sin Id agrega una nueva; con Id mueve esa. Puede mover cualquiera: para eso está el historial
        public Task<Mundo> Decorar(Decoracion? d) => ConTurno(async yo =>
        {
            var tipo = Corto(d?.Tipo, 16);
            if (d == null || !Tipos.Contains(tipo) || !Sirve(d.X, -26, 80) || !Sirve(d.Y, -3, 6) || !Sirve(d.Z, -27, 2) || !Sirve(d.Giro, -1e4, 1e4)) return Mundo.Mal("Esa decoración no se entiende.");
            if (d.Y < .3 && Libres.Any(l => d.X > l[0] && d.X < l[1] && d.Z > l[2] && d.Z < l[3])) return Mundo.Mal("Ahí taparía el paso.");
            Decoracion? antes = null;
            Decoracion nueva;
            lock (Traba)
            {
                if (!string.IsNullOrEmpty(d.Id))
                {
                    if (!Decoraciones.TryGetValue(d.Id, out antes)) return Mundo.Mal("Esa decoración ya no está.");
                    nueva = antes.Copia();
                }
                else
                {
                    if (Decoraciones.Count >= MaxDecoraciones) return Mundo.Mal("No entra ninguna más. Saquen alguna.");
                    if (Decoraciones.Values.Count(q => q.Dueno == yo.Dueno) >= MaxPorPersona) return Mundo.Mal($"Ya pusiste {MaxPorPersona}. Sacá alguna.");
                    nueva = new Decoracion { Id = Guid.NewGuid().ToString("N"), Tipo = tipo, Nombre = yo.Nombre, Dueno = yo.Dueno, Cuando = Ahora() };
                }
            }
            nueva.X = d.X; nueva.Y = d.Y; nueva.Z = d.Z; nueva.Giro = d.Giro;
            var dato = Corto(d.Dato, 16);
            nueva.Dato = dato == "" ? null : dato;
            return await Aplicar(yo, antes == null ? "puso" : "movió", nueva.Id, nueva, antes);
        });

        public Task<Mundo> Quitar(string? id) => ConTurno(async yo =>
        {
            Decoracion? antes;
            lock (Traba) if (!Decoraciones.TryGetValue(id ?? "", out antes)) return Mundo.Mal("Esa decoración ya no está.");
            return await Aplicar(yo, "sacó", antes.Id, null, antes);
        });

        // Deja esa decoración como estaba antes del cambio
        public Task<Mundo> Deshacer(int cambio) => ConTurno(async yo =>
        {
            Cambio? c;
            Decoracion? hoy;
            lock (Traba)
            {
                c = Cambios.FirstOrDefault(q => q.Numero == cambio);
                if (c == null) return Mundo.Mal("Ese cambio ya no se puede deshacer.");
                if (c.Deshecho) return Mundo.Mal("Ese cambio ya se deshizo.");
                Decoraciones.TryGetValue(c.Id, out hoy);
                if (hoy == null && c.Antes != null && Decoraciones.Count >= MaxDecoraciones) return Mundo.Mal("No entra ninguna más. Saquen alguna.");
            }
            var r = hoy == null && c.Antes == null ? new Mundo() : await Aplicar(yo, "deshizo", c.Id, c.Antes?.Copia(), hoy);
            if (r.Error != null) return r;
            lock (Traba) c.Deshecho = true;
            await Clients.Group(Grupo).SendAsync("Deshecho", c.Numero);
            return r;
        });

        async Task DejarMundo()
        {
            Caminante? yo;
            lock (Traba) Caminantes.Remove(Context.ConnectionId, out yo);
            if (yo != null) await Clients.OthersInGroup(Grupo).SendAsync("Salio", yo.Id);
        }
    }
}
