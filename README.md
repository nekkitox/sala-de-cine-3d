# Sala de cine 3D

Juego en primera persona para elegir qué película ver. Se camina por un cine, se proponen películas y se votan en la sala: en solitario, en grupo pasándose el aparato, u online con hasta 6 personas.

Se puede jugar en primera o tercera persona (tecla V), saltar (espacio) y canjear puntos por personajes, colores, sombreros y baldes en la Boletería. Las apariencias son solo estéticas: no cambian los votos.

Está pensado para sumarse a [Noche de Cine](https://noche-de-cine.vercel.app). Los pasos para instalarlo están en [PARA-WEBY.md](PARA-WEBY.md).

## Probarlo

Hace falta el SDK de .NET 11 y conexión a internet.

```powershell
git clone https://github.com/nekkitox/sala-de-cine-3d.git
cd sala-de-cine-3d
dotnet run --project servidor/prueba
```

Después, abrir http://localhost:5080. Para probar el modo online, abrirlo en dos ventanas.

## Dónde está cada cosa

- `juego/index.html`: todo el juego (estilos, datos y código) en un solo archivo, sin compilación. Los ajustes están al principio, en `window.NOCHE`.
  - `HISTORIAL` y `PENDIENTES`: las listas de películas.
  - `arrancar()`: la escena 3D, el catálogo, la votación y los controles.
  - "Función online": las salas, del lado del juego.
  - `TIENDA` y `PUNTOS`: qué se desbloquea, cuánto cuesta y cómo se suma. Los puntos se guardan en el navegador; todos pasan por `sumarPuntos()`.
  - `CUERPOS` y `SOMBREROS`: las piezas de cada personaje.
  - `VC` y `muebles`: el videoclub. Arma un mueble por género y el local se alarga solo si se suman pelis.
  - `cargarTodo()`: la pantalla de carga, que baja los pósters antes de dejar entrar.
  - `mezclarPosters()`: el botón del hall que cambia los seis pósters.
- `juego/sinopsis.json`: las sinopsis, por id de película.
- `servidor/JuegoHub.cs`: las salas online, con SignalR. Viven en memoria, sin base de datos.
- `servidor/prueba/`: servidor para probar en una compu. No se instala.

## Estado

El modo online se probó en una sola compu. Falta probarlo en internet, en celulares reales y en el servidor de Noche de Cine.

Usa [three.js](https://threejs.org), Google Fonts e imágenes de [TMDB](https://www.themoviedb.org). Este producto usa TMDB, pero no está avalado ni certificado por TMDB.
