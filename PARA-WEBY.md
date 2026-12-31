# Sumar el juego online a Noche de Cine

"Sala de cine 3D" es un juego para elegir qué película ver. Online hay **una sola sala, siempre abierta**: la gente se ve caminando, la decora entre todos, y cada persona propone y vota desde su aparato (hasta 6 por función).

Son cuatro archivos para copiar y dos líneas para cambiar. No usa paquetes extra y no modifica nada de lo que ya existe. Para que las decoraciones queden guardadas hay que conectar la base de datos (ver "Guardar la sala").

**Importante:** esto se armó sin ver el código de Noche de Cine. Por lo que se ve desde afuera, la página es Next.js y el servidor usa SignalR en .NET. Si no es así, avisá antes de seguir.

## Qué trae

| Archivo | Adónde va |
|---|---|
| `juego/index.html` | Página: `public/juego.html` (cambia de nombre) |
| `juego/sinopsis.json` | Página: `public/sinopsis.json` |
| `servidor/JuegoHub.cs` | Proyecto del servidor, en cualquier carpeta. La función: proponer y votar |
| `servidor/Mundo.cs` | Al lado del anterior. La sala compartida: gente y decoraciones |
| `servidor/prueba/` | No se instala: es solo para probar en una compu |

## Instalación

Conviene hacerlo en una rama aparte.

**1. Servidor.** Copiar `JuegoHub.cs` y `Mundo.cs` al proyecto y agregar esta línea en `Program.cs`, junto a los otros `MapHub`:

```csharp
app.MapHub<SalaDeCine.JuegoHub>("/juegoHub");
```

`AddSignalR()` ya debería estar, porque la página usa otros hubs.

**2. Página.** Copiar los dos archivos de `juego/` a `public/`, con los nombres de la tabla.

**3. Conectarlos.** En `public/juego.html`, línea 17, poner la dirección real del servidor:

```js
window.NOCHE={datos:'',posters:true,enLinea:'https://SERVIDOR/juegoHub'};
```

**4. Publicar primero el servidor y después la página.** El juego queda en `/juego.html`. Falta sumar un enlace desde el menú de la página, donde prefieras.

## Guardar la sala

Sin este paso todo funciona, pero las decoraciones se pierden cuando el servidor se reinicia.

Hay que hacer una clase que cumpla `IGuardarSala` (tres métodos) y registrarla en `Program.cs`:

```csharp
builder.Services.AddScoped<SalaDeCine.IGuardarSala, GuardarEnBase>();
```

Con Entity Framework sería algo así. Es un ejemplo sin compilar: `MiContexto` es el contexto de Noche de Cine, con un `DbSet<Decoracion> Decoraciones` y su migración.

```csharp
public class GuardarEnBase : IGuardarSala
{
    readonly MiContexto db;
    public GuardarEnBase(MiContexto db) => this.db = db;

    public Task<List<Decoracion>> Traer() => db.Decoraciones.AsNoTracking().ToListAsync();

    public async Task Guardar(Decoracion d)
    {
        var ya = await db.Decoraciones.FindAsync(d.Id);
        if (ya == null) db.Decoraciones.Add(d); else db.Entry(ya).CurrentValues.SetValues(d);
        await db.SaveChangesAsync();
    }

    public async Task Sacar(string id)
    {
        var ya = await db.Decoraciones.FindAsync(id);
        if (ya != null) { db.Decoraciones.Remove(ya); await db.SaveChangesAsync(); }
    }
}
```

- La sala se lee de la base una sola vez, cuando entra la primera persona. Si se cambia la tabla a mano, hay que reiniciar el servidor.
- Si la base falla al guardar, el cambio no se aplica y la persona ve un aviso.
- `GuardarEnArchivo`, en `Mundo.cs`, es la versión que usa el servidor de prueba.

## Cómo saber si quedó bien

1. Abrir `/juego.html`: tiene que aparecer el botón "Online".
2. Entrar desde dos aparatos: cada persona tiene que ver a la otra caminando.
3. Poner una decoración (tecla C o el pincel): tiene que aparecer en los dos.
4. En los dos, tocar "Función online" en el menú, proponer, empezar y votar. El tablero del hall muestra quién falta, y el resultado tiene que ser el mismo.
5. Reiniciar el servidor: la decoración tiene que seguir ahí.

## Si algo falla

- **No aparece el botón "Online":** `enLinea` quedó vacío en la línea 17.
- **El botón está, pero no conecta:** casi seguro es CORS. El servidor tiene que aceptar el dominio de la página, con credenciales. Si los otros hubs ya funcionan desde ese dominio, lo más probable es que alcance con la misma configuración. Si no hay ninguna, es algo así, antes de los `MapHub`:

  ```csharp
  // con los servicios
  builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
      .WithOrigins("https://noche-de-cine.vercel.app")
      .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

  // después de crear app
  app.UseCors();
  ```

- **`/juego.html` manda al inicio de sesión:** hay que exceptuar `/juego.html` y `/sinopsis.json` en el middleware, o dejarlo así si solo van a jugar usuarios registrados.
- **La página se ve vacía o sin posters:** si hay una política de contenido (CSP), tiene que permitir `cdn.jsdelivr.net`, `unpkg.com`, `fonts.googleapis.com`, `fonts.gstatic.com`, `image.tmdb.org` y el servidor (`https://` y `wss://`).
- **No compila `JuegoHub.cs`:** necesita C# 10, o sea .NET 6 o posterior.

## Para tener en cuenta

- **La función vive en memoria.** Si el servidor se reinicia o se duerme, la votación en curso se pierde. Las decoraciones no, si se conectó la base. Si hay más de una instancia, no funciona.
- **No pide inicio de sesión.** Entra y decora cualquiera que llegue a la página, con el nombre que escriba. Si la conexión llega con un usuario (`Context.UserIdentifier`), se usa ese para contar cuántas puso cada persona. Para exigirlo, agregar `.RequireAuthorization()` al `MapHub`.
- **Cualquiera puede mover o sacar cosas, de cualquiera.** Los últimos 60 cambios se ven con nombre y se pueden deshacer; esa lista se pierde al reiniciar.
- **Límites:** 24 personas a la vez, 300 decoraciones en total y 40 por persona. Están al principio de `JuegoHub`, en `Mundo.cs`.
- **Los puntos se cuentan en el navegador.** El servidor no controla si alguien canjeó la decoración que pone.
- **El tablero del hall muestra la función del juego,** no las propuestas que se cargan en la página. Para mostrar esas hay que conectar las dos cosas.
- **Los votos no se guardan en Noche de Cine.** El resultado se ve solo en el juego.
- **Qué se probó:** en una sola compu, con .NET 11 y varias personas simuladas: función completa, decorar, límites, deshacer, corte de conexión y reinicio del servidor. La instalación con la página y el servidor en direcciones distintas se probó con una versión anterior, sin la sala compartida. Falta probarlo en internet, en celulares reales y con versiones anteriores de .NET.

## Probarlo antes en una compu

Con el SDK de .NET 11, desde la carpeta principal:

```powershell
dotnet run --project servidor/prueba
```

Después, abrir http://localhost:5080 en dos ventanas. Para que cuenten como dos personas distintas, una tiene que ser de incógnito. Lo que se ponga queda en `servidor/prueba/sala-guardada.json`; para empezar de cero, borrar ese archivo con el servidor cerrado.

## Para sacarlo

Borrar los cuatro archivos, la línea de `MapHub` y, si se conectó la base, la clase de guardado con su tabla.
