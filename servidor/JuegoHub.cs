// Función online de Sala de cine 3D: proponer, votar y ver los resultados. Va junto con Mundo.cs, sin paquetes extra.
// Para sumarlo a un servidor ASP.NET Core que ya usa SignalR alcanza con copiar los dos archivos y agregar en Program.cs:
//     app.MapHub<SalaDeCine.JuegoHub>("/juegoHub");
// Hay una sola función a la vez y vive en memoria: si el servidor se reinicia, se arma otra. Todos tienen que estar en la misma instancia.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;

namespace SalaDeCine
{
    // Los nombres del JSON van fijos para que no dependan de la configuración del servidor
    public class Peli
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("t")] public string Titulo { get; set; } = "";
        [JsonPropertyName("a")] public int Anio { get; set; }
    }

    public class PersonaVista
    {
        [JsonPropertyName("pid")] public string Pid { get; set; } = "";
        [JsonPropertyName("n")] public string Nombre { get; set; } = "";
        [JsonPropertyName("on")] public bool Conectada { get; set; }
        [JsonPropertyName("cant")] public int Cantidad { get; set; }
        [JsonPropertyName("voto")] public bool Voto { get; set; }
        [JsonPropertyName("fuera")] public bool Fuera { get; set; }
    }

    public class VotoVista
    {
        [JsonPropertyName("pid")] public string Pid { get; set; } = "";
        [JsonPropertyName("orden")] public int[] Orden { get; set; } = Array.Empty<int>();
    }

    // Lo que ven todos. Quién propuso cada peli y los votos viajan recién con los resultados
    public class Estado
    {
        [JsonPropertyName("v")] public long Version { get; set; }
        [JsonPropertyName("cod")] public string Codigo { get; set; } = "";
        [JsonPropertyName("fase")] public string Fase { get; set; } = "sala";
        [JsonPropertyName("ronda")] public int Ronda { get; set; }
        [JsonPropertyName("org")] public string? Organiza { get; set; }
        [JsonPropertyName("gente")] public List<PersonaVista> Gente { get; set; } = new();
        [JsonPropertyName("pelis")] public List<Peli> Pelis { get; set; } = new();
        [JsonPropertyName("duenos")] public List<string>? Duenos { get; set; }
        [JsonPropertyName("votos")] public List<VotoVista>? Votos { get; set; }
    }

    public class Respuesta
    {
        [JsonPropertyName("error")] public string? Error { get; set; }
        [JsonPropertyName("pid")] public string? Pid { get; set; }
        [JsonPropertyName("token")] public string? Token { get; set; }
        [JsonPropertyName("estado")] public Estado? Estado { get; set; }
        [JsonPropertyName("mias")] public List<Peli>? Mias { get; set; }
        public static Respuesta Mal(string e) => new() { Error = e };
    }

    public partial class JuegoHub : Hub
    {
        const int MaxGente = 6, MaxPropuestas = 2, MaxNombre = 14;
        const string Letras = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // sin las que se confunden: I, L, O, 0 y 1

        static readonly TimeSpan Espera = TimeSpan.FromSeconds(30), Abandono = TimeSpan.FromMinutes(2);
        // Como hay una sola función, si quedó trabada en una de estas fases, quien llega arranca otra ronda
        static readonly TimeSpan MaxResultados = TimeSpan.FromMinutes(3), MaxVotar = TimeSpan.FromMinutes(10);

        class Persona
        {
            public string Pid = "", Token = "", Nombre = "";
            public string? Conexion;
            public bool Fuera;
            public DateTime Corte;
            public List<Peli> Propuestas = new();
            public int[]? Voto;
        }

        class Sala
        {
            public string Codigo = "", Fase = "sala";
            public DateTime Desde = DateTime.UtcNow; // cuándo empezó esta fase
            public int Ronda = 1;
            public long Version;
            public List<Persona> Gente = new();
            public List<(Peli Peli, string Pid)> Candidatas = new();
            public bool Cerrada;
            // Organiza la primera persona conectada. Si se va quien creó la sala, sigue otra
            public Persona? Organiza => Gente.FirstOrDefault(p => p.Conexion != null && !p.Fuera);

            public Estado Ver()
            {
                var fin = Fase == "resultados";
                return new Estado
                {
                    Version = ++Version, Codigo = Codigo, Fase = Fase, Ronda = Ronda, Organiza = Organiza?.Pid,
                    Gente = Gente.Select(p => new PersonaVista { Pid = p.Pid, Nombre = p.Nombre, Conectada = p.Conexion != null, Cantidad = p.Propuestas.Count, Voto = p.Voto != null, Fuera = p.Fuera }).ToList(),
                    // Mientras proponen van por título, para no decir de quién es cada una: eso se sabe al final
                    Pelis = Fase == "sala" ? Gente.SelectMany(p => p.Propuestas).OrderBy(q => q.Titulo, StringComparer.Ordinal).ToList() : Candidatas.Select(c => c.Peli).ToList(),
                    Duenos = fin ? Candidatas.Select(c => c.Pid).ToList() : null,
                    Votos = fin ? Gente.Where(p => p.Voto != null).Select(p => new VotoVista { Pid = p.Pid, Orden = p.Voto! }).ToList() : null
                };
            }

            public void Pasar(string fase) { Fase = fase; Desde = DateTime.UtcNow; }

            public void OtraRonda()
            {
                Pasar("sala");
                Ronda++;
                Candidatas = new();
                Gente.RemoveAll(p => p.Fuera);
                foreach (var p in Gente) { p.Propuestas = new(); p.Voto = null; }
            }

            public void ContarSiEstan()
            {
                if (Fase == "votar" && Gente.Any(p => p.Voto != null) && Gente.All(p => p.Voto != null || p.Fuera)) Pasar("resultados");
            }
        }

        static readonly object Puerta = new();
        static Sala? unica;

        static string Azar(int n) => new(Enumerable.Range(0, n).Select(_ => Letras[RandomNumberGenerator.GetInt32(Letras.Length)]).ToArray());

        static string Nombre(string? n)
        {
            var s = new string((n ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (s.Length <= MaxNombre) return s;
            return s.Substring(0, char.IsHighSurrogate(s[MaxNombre - 1]) ? MaxNombre - 1 : MaxNombre).Trim();
        }

        // La única función. Si quedó abandonada se arma otra, y quien se fue hace rato deja libre su lugar
        static Sala LaSala(string? token)
        {
            lock (Puerta)
            {
                if (unica != null)
                    lock (unica)
                    {
                        var ya = DateTime.UtcNow;
                        bool SeFue(Persona p) => p.Conexion == null && p.Token != token && (p.Fuera || ya - p.Corte > Abandono);
                        if (unica.Fase == "sala") unica.Gente.RemoveAll(SeFue);
                        else if (unica.Gente.All(SeFue)) unica.Cerrada = true;
                        if (!unica.Cerrada) return unica;
                    }
                return unica = new Sala { Codigo = Azar(5) };
            }
        }

        // Dónde está sentada esta conexión
        (Sala? sala, string pid) Donde() => (Context.Items.TryGetValue("sala", out var s) ? s as Sala : null, Context.Items.TryGetValue("pid", out var p) ? p as string ?? "" : "");

        // A quienes están en la función, y a toda la sala compartida para el tablero del hall
        Task Avisar(Sala s, Estado e) => Task.WhenAll(Clients.Group("juego-" + s.Codigo).SendAsync("Estado", e), Clients.Group(Grupo).SendAsync("Funcion", e));

        static Estado? FuncionDeHoy()
        {
            lock (Puerta)
            {
                if (unica == null) return null;
                lock (unica) return unica.Ver();
            }
        }

        // Hace un cambio con la sala trabada y le manda el estado nuevo a todos
        async Task<Respuesta> Cambiar(Func<Sala, Persona, string?> cambio)
        {
            var (s, pid) = Donde();
            if (s == null) return Respuesta.Mal("No estás en la función.");
            Estado e;
            lock (s)
            {
                var yo = s.Gente.FirstOrDefault(p => p.Pid == pid && p.Conexion == Context.ConnectionId);
                if (yo == null || s.Cerrada) return Respuesta.Mal("Ya no estás en la función.");
                var error = cambio(s, yo);
                if (error != null) return Respuesta.Mal(error);
                e = s.Ver();
            }
            await Avisar(s, e);
            return new Respuesta { Estado = e };
        }

        // Con token se vuelve al mismo lugar después de un corte o de recargar la página
        public async Task<Respuesta> Entrar(string? nombre, string? token)
        {
            if (Donde().sala != null) return Respuesta.Mal("Ya estás en la función.");
            var s = LaSala(token);
            Persona? yo;
            string? vieja = null;
            lock (s)
            {
                if (s.Cerrada) return Respuesta.Mal("La función se cerró recién. Probá de nuevo.");
                yo = string.IsNullOrEmpty(token) ? null : s.Gente.FirstOrDefault(p => p.Token == token && !p.Fuera);
                if (yo == null)
                {
                    var n = Nombre(nombre);
                    if (n == "") return Respuesta.Mal(string.IsNullOrEmpty(token) ? "Falta tu nombre." : "Ya no tenés lugar en la función.");
                    var igual = s.Gente.FirstOrDefault(p => !p.Fuera && string.Equals(p.Nombre, n, StringComparison.OrdinalIgnoreCase));
                    if (igual != null && igual.Conexion != null) return Respuesta.Mal("Ya hay alguien con ese nombre.");
                    // Cerró la página y volvió con el mismo nombre. Se espera un rato para no sacarle el lugar a quien tuvo un corte corto
                    if (igual != null && DateTime.UtcNow - igual.Corte < Espera) return Respuesta.Mal("Esa persona se desconectó recién. Probá en medio minuto.");
                    if (igual != null) { yo = igual; yo.Token = Guid.NewGuid().ToString("N"); }
                    else
                    {
                        if (s.Fase != "sala" && DateTime.UtcNow - s.Desde > (s.Fase == "votar" ? MaxVotar : MaxResultados)) s.OtraRonda();
                        if (s.Fase != "sala") return Respuesta.Mal(s.Fase == "votar" ? "Están votando. Entrá en la próxima." : "Están viendo los resultados. Probá en unos minutos.");
                        if (s.Gente.Count >= MaxGente) return Respuesta.Mal($"La función está llena: entran {MaxGente}.");
                        yo = new Persona { Pid = Azar(8), Token = Guid.NewGuid().ToString("N"), Nombre = n };
                        s.Gente.Add(yo);
                    }
                }
                vieja = yo.Conexion;
                yo.Conexion = Context.ConnectionId;
                Context.Items["sala"] = s;
                Context.Items["pid"] = yo.Pid;
            }
            if (vieja != null && vieja != Context.ConnectionId)
            {
                await Clients.Client(vieja).SendAsync("Afuera", "Abriste la función en otra pestaña");
                await Groups.RemoveFromGroupAsync(vieja, "juego-" + s.Codigo);
            }
            await Groups.AddToGroupAsync(Context.ConnectionId, "juego-" + s.Codigo);
            // La respuesta se arma recién acá, por si algo cambió mientras se sumaba al grupo
            Respuesta? r = null;
            lock (s)
            {
                if (yo.Conexion == Context.ConnectionId && s.Gente.Contains(yo)) r = new Respuesta { Pid = yo.Pid, Token = yo.Token, Mias = yo.Propuestas.ToList(), Estado = s.Ver() };
            }
            if (r == null)
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, "juego-" + s.Codigo);
                return Respuesta.Mal("Te sacaron de la función.");
            }
            await Avisar(s, r.Estado!);
            return r;
        }

        // Reemplaza mis propuestas. Las que ya propuso otra persona se descartan y vuelve la lista que quedó
        public async Task<Respuesta> Proponer(List<Peli>? pelis)
        {
            List<Peli> mias = new();
            var repetida = false;
            var r = await Cambiar((s, yo) =>
            {
                if (s.Fase != "sala") return "Ya se está votando.";
                foreach (var p in (pelis ?? new()).Where(p => p != null).Take(10))
                {
                    if (mias.Count >= MaxPropuestas || mias.Any(q => q.Id == p.Id)) continue;
                    if (s.Gente.Any(o => o != yo && o.Propuestas.Any(q => q.Id == p.Id))) { repetida = true; continue; }
                    var t = p.Titulo ?? "";
                    mias.Add(new Peli { Id = p.Id, Anio = p.Anio, Titulo = t.Length > 120 ? t.Substring(0, 120) : t });
                }
                yo.Propuestas = mias;
                return null;
            });
            if (r.Error != null) return r;
            return new Respuesta { Mias = mias, Error = repetida ? "Esa ya la propuso otra persona." : null };
        }

        public Task<Respuesta> Empezar() => Cambiar((s, yo) =>
        {
            if (s.Organiza != yo) return "Empieza quien organiza.";
            if (s.Fase != "sala") return "Ya se está votando.";
            if (s.Gente.Count(p => p.Conexion != null) < 2) return "Tienen que ser al menos dos.";
            var l = s.Gente.SelectMany(p => p.Propuestas.Select(q => (q, p.Pid))).ToList();
            if (l.Count < 2) return "Elijan al menos dos pelis.";
            for (var i = l.Count - 1; i > 0; i--) { var j = RandomNumberGenerator.GetInt32(i + 1); (l[i], l[j]) = (l[j], l[i]); }
            s.Candidatas = l;
            foreach (var p in s.Gente) p.Voto = null;
            s.Pasar("votar");
            return null;
        });

        // orden: los números de las pelis, de la que más quiere a la que menos
        public Task<Respuesta> Votar(int ronda, int[]? orden) => Cambiar((s, yo) =>
        {
            if (s.Fase != "votar" || s.Ronda != ronda) return "Esa votación ya cerró.";
            var n = s.Candidatas.Count;
            if (orden == null || orden.Length != n || orden.Distinct().Count() != n || orden.Any(k => k < 0 || k >= n)) return "Ese voto no se entiende.";
            yo.Voto = orden;
            s.ContarSiEstan();
            return null;
        });

        public Task<Respuesta> ContarYa() => Cambiar((s, yo) =>
        {
            if (s.Organiza != yo) return "Eso lo decide quien organiza.";
            if (s.Fase != "votar") return "Esa votación ya cerró.";
            if (s.Gente.All(p => p.Voto == null)) return "Todavía no votó nadie.";
            s.Pasar("resultados");
            return null;
        });

        // Otra ronda con la misma gente. Lo puede pedir cualquiera cuando ya hay resultados
        public Task<Respuesta> OtraRonda(int ronda) => Cambiar((s, yo) =>
        {
            if (s.Ronda != ronda || s.Fase == "sala") return null; // ya la pidió otra persona
            if (s.Fase != "resultados") return "Todavía están votando.";
            s.OtraRonda();
            return null;
        });

        static void Irse(Sala s, Persona p)
        {
            p.Conexion = null;
            if (s.Fase == "sala") s.Gente.Remove(p);
            else { p.Fuera = true; s.ContarSiEstan(); } // queda en la lista: sus pelis siguen en juego
            if (s.Gente.All(q => q.Fuera)) s.Cerrada = true;
        }

        public async Task<Respuesta> Salir()
        {
            var (s, _) = Donde();
            var r = await Cambiar((s, yo) => { Irse(s, yo); return null; });
            Context.Items.Remove("sala");
            Context.Items.Remove("pid");
            if (s != null) await Groups.RemoveFromGroupAsync(Context.ConnectionId, "juego-" + s.Codigo);
            return r;
        }

        public async Task<Respuesta> Sacar(string pid)
        {
            string? con = null;
            var r = await Cambiar((s, yo) =>
            {
                if (s.Organiza != yo) return "Eso lo decide quien organiza.";
                if (s.Fase != "sala") return "Esperá a que termine la votación.";
                var p = s.Gente.FirstOrDefault(p => p.Pid == pid && p != yo);
                if (p == null) return null;
                con = p.Conexion;
                Irse(s, p);
                return null;
            });
            if (con != null)
            {
                await Clients.Client(con).SendAsync("Afuera", "Te sacaron de la función");
                await Groups.RemoveFromGroupAsync(con, "juego-" + r.Estado!.Codigo);
            }
            return r;
        }

        public override async Task OnDisconnectedAsync(Exception? error)
        {
            await DejarMundo();
            var (s, pid) = Donde();
            if (s != null)
            {
                Estado? e = null;
                lock (s)
                {
                    var yo = s.Gente.FirstOrDefault(p => p.Pid == pid && p.Conexion == Context.ConnectionId);
                    if (yo != null) { yo.Conexion = null; yo.Corte = DateTime.UtcNow; e = s.Ver(); }
                }
                if (e != null) await Avisar(s, e);
            }
            await base.OnDisconnectedAsync(error);
        }
    }
}
