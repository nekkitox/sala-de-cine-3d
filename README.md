# Sala de cine 3D

Juego en primera persona para elegir qué película ver. Se camina por un cine, se proponen películas y se votan en la sala: en solitario, en grupo pasándose el aparato, u online con hasta 6 personas. Online hay una sala única y permanente: la gente se ve caminando y la decora entre todos.

Se puede jugar en primera o tercera persona (tecla V), saltar (espacio) y canjear puntos por personajes, colores, sombreros y baldes en la Boletería. Las apariencias son solo estéticas: no cambian los votos.

Con la tecla C (o el pincel) se decora: plantas, cuadros, luces y muñecos. Cualquiera puede mover o sacar cosas, y los últimos cambios se pueden deshacer. Sin servidor también se puede, pero queda solo en ese navegador.

Está pensado para sumarse a [Noche de Cine](https://noche-de-cine.vercel.app). Los pasos para instalarlo están en [PARA-WEBY.md](PARA-WEBY.md).

## Probarlo

Hace falta el SDK de .NET 11 y conexión a internet.

```powershell
git clone https://github.com/nekkitox/sala-de-cine-3d.git
cd sala-de-cine-3d
dotnet run --project servidor/prueba
```

Después, abrir http://localhost:5080. Para probar el modo online, abrirlo en dos ventanas, una de ellas de incógnito.

## Dónde está cada cosa

- `juego/index.html`: todo el juego (estilos, datos y código) en un solo archivo, sin compilación. Los ajustes están al principio, en `window.NOCHE`.
  - `HISTORIAL` y `PENDIENTES`: las listas de películas.
  - `arrancar()`: la escena 3D, el catálogo, la votación y los controles.
  - "Función online": la votación compartida, del lado del juego.
  - "La sala compartida": gente, decoraciones y modo decorar. `DECOS` tiene nombres, precios y tamaños; `FORMAS`, las piezas. Una decoración nueva también va en `Tipos`, en `Mundo.cs`. Lo mismo con `ZONAS` y `Libres`, los pasillos donde no se puede poner nada.
  - `datosTablero()` y `pintarTablero()`: el tablero del hall con las propuestas, la votación y la ganadora.
  - `TIENDA` y `PUNTOS`: qué se desbloquea, cuánto cuesta y cómo se suma. Los puntos se guardan en el navegador; todos pasan por `sumarPuntos()`.
  - `CUERPOS` y `SOMBREROS`: las piezas de cada personaje.
  - `VC` y `muebles`: el videoclub. Arma un mueble por género y el local se alarga solo si se suman pelis.
  - `cargarTodo()`: la pantalla de carga, que baja los pósters antes de dejar entrar.
  - `mezclarPosters()`: el botón del hall que cambia los seis pósters.
- `juego/sinopsis.json`: las sinopsis, por id de película.
- `servidor/JuegoHub.cs`: la función online, con SignalR. Hay una sola y vive en memoria.
- `servidor/Mundo.cs`: la sala compartida. Guarda las decoraciones a través de `IGuardarSala`, que se puede conectar a cualquier base.
- `servidor/prueba/`: servidor para probar en una compu. No se instala.

## Estado

El modo online se probó en una sola compu. Falta probarlo en internet, en celulares reales y en el servidor de Noche de Cine.

Usa [three.js](https://threejs.org), Google Fonts e imágenes de [TMDB](https://www.themoviedb.org). Este producto usa TMDB, pero no está avalado ni certificado por TMDB.
