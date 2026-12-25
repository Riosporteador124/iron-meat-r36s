# Iron Meat · R36S

![Iron Meat · Dani](iron-meat.png)

**[Descargar iron-meat-r36s.zip](https://github.com/Riosporteador124/iron-meat-r36s/releases/download/r36s-2026-12-23/iron-meat-r36s.zip)** · [Releases](https://github.com/Riosporteador124/iron-meat-r36s/releases) · [SHA-256](SHA256SUMS.txt)

[Controles](#controles) · [Rendimiento](#rendimiento) · [Ayuda](#ayuda) · [Licencia MIT](LICENSE)

**Probado por Dani en dArkOSRE, dArkOSClone, dArkOSEN y ArkOSClone.**

Adquiere [Iron Meat en GOG](https://www.gog.com/es/game/iron_meat). Necesitas tu propia copia original. El ZIP del adaptador no incluye el juego.

**Versión requerida** · GOG para Windows · Unity 6000.0.49f1 · IronMeat.dll

> **Antes de empezar** · Guarda los originales en tu PC. Tras verificar la instalación, la consola elimina los archivos usados de gamedata. Conserva ironmeat-pc/saves/ para proteger tus partidas.

## Código del adaptador

[Explorar el código en GitHub](src/) · [Iron Meat.sh](src/Iron%20Meat.sh)

Se incluyen los preparadores para consola y Windows y la integración de Unity. Los archivos de entrada, FPS y proyecto de C# de la carpeta source proceden también del paquete interno adapter-sources.zip.

- [memory-session.sh](src/ironmeat-pc/compat/memory-session.sh)
- [native-graphics.sh](src/ironmeat-pc/compat/native-graphics.sh)
- [portcompat.sh](src/ironmeat-pc/compat/portcompat.sh)
- [port_clocks.py](src/ironmeat-pc/port_clocks.py)
- [preparar.py](src/ironmeat-pc/preparar.py)
- [ironmeat_fps.c](src/ironmeat-pc/source/ironmeat_fps.c)
- [IronMeatLocal.cs](src/ironmeat-pc/source/IronMeatLocal.cs)
- [portlibs.sh](src/ironmeat-pc/compat/portlibs.sh)

La carpeta `src/` reúne los archivos de código disponibles en el paquete de distribución. Es una publicación parcial. Faltan componentes para recompilar el port completo desde cero. Para jugar, descarga el ZIP de [Releases](https://github.com/Riosporteador124/iron-meat-r36s/releases/latest) y usa tu propia copia del juego.

## Instalación

1. Extrae iron-meat-r36s.zip en ports/ de la microSD. Deja Iron Meat.sh junto a ironmeat-pc/.
2. En ports/ironmeat-pc/gamedata/ coloca los datos de tu copia original. Copia una carpeta con Iron Meat_Data y MonoBleedingEdge/etc. Verifica que Iron Meat_Data/Managed contenga IronMeat.dll.
3. Reserva 5,5 GiB adicionales. Conecta la consola a Internet para obtener los módulos oficiales de Unity durante el primer inicio.
4. Abre Ports → Iron Meat y espera a que termine la preparación. Si la cancelas, abre el port de nuevo para continuar.

### Preparación sin conexión

Coloca en `gamedata/` los dos instaladores oficiales de Unity de esta versión antes de abrir el port.

- `UnitySetup-Android-Support-for-Editor-6000.0.49f1.exe`
- `UnitySetup64-6000.0.49f1.exe`

### Alternativa en Windows x64

Extrae el paquete, coloca los datos de GOG en `ironmeat-pc/gamedata/` y abre `Preparar Iron Meat en Windows.cmd`. Cuando termine, copia el lanzador y la carpeta `ironmeat-pc/` con `game/` a la consola. Esta preparación conserva los originales en Windows.

### Comprobación de archivos

Ejemplo con una carpeta llamada Iron Meat. Copia el contenido completo de las carpetas indicadas en la instalación.

- `ports/ironmeat-pc/gamedata/Iron Meat/Iron Meat_Data/Managed/IronMeat.dll`
- `ports/ironmeat-pc/gamedata/Iron Meat/MonoBleedingEdge/etc/mono/config`

## Controles

Usa la configuración de mando del juego para consultar los botones asignados a salto, disparo y cambio de arma. La tabla describe las acciones según su función.

| Control | Acción |
| --- | --- |
| Cruceta o stick izquierdo | Correr y dirigir el disparo. Combina dos direcciones para apuntar en diagonal. |
| Disparo + dirección | Mantén el fuego mientras avanzas o apuntas hacia arriba. |
| Botón de apuntado fijo + dirección | Mantén pulsado el botón de hombro asignado para apuntar sin desplazarte. |
| Salto + disparo | Mantén el ataque en el aire para alcanzar blancos elevados. |
| Cambio de arma | Alterna entre las dos armas que llevas equipadas. |
| R3 · pulsa el stick derecho | Mostrar u ocultar los FPS. El contador empieza oculto. |
| Select + Start | Cancelar la preparación o salir del juego. |

### Práctica de tiro

1. Prueba primero el apuntado fijo en terreno llano. Mantén pulsado el botón de hombro y apunta en diagonal sin avanzar.
2. Suelta el apuntado fijo antes de correr. Practica el salto mientras mantienes el disparo.
3. Cuando tengas dos armas, alterna entre ellas para comprobar cuál te conviene contra grupos y cuál contra un objetivo único.

[Referencia de juego y apuntado de Iron Meat](https://videochums.com/article/retro-inspired-indie-games-part-12)

## Rendimiento

Los promedios cambian con la cantidad de enemigos en pantalla. Para comparar ajustes, repite el mismo tramo de City con el contador activado.

| Escena | FPS registrados |
| --- | --- |
| Menús y cinemáticas | 60–60,8 |
| Moon | 58,4 |
| Forest | 53,2 |
| Boss Rush · Tanque | 46,8 |
| City · en movimiento | 35–40 |
| City · combate intenso | 32,9 |

## Cómo se adaptó

El adaptador convierte los datos y los shaders de Unity. El programa de inicio usa ARMv7 sobre Linux ARM64 con SDL2 de 32 bits, EGL, OpenGL ES y ALSA. Ajusta la resolución interna a las proporciones de la pantalla.

El port prioriza el mando que detecta Unity y activa un mando virtual si no encuentra uno. En una pantalla 4:3 usa una resolución interna de 320 × 240 y duplica la imagen a 640 × 480.

## Ayuda

### ¿Cómo conservo mis partidas?

Antes de actualizar, copia ports/ironmeat-pc/saves/ al PC. Conserva esa carpeta al instalar una versión nueva.

### ¿Por qué desaparecieron los originales?

Si gamedata queda vacía después de una preparación correcta, abre el juego desde Ports. Solo necesitas volver a copiar los originales para reinstalar.

### ¿Qué reviso si falla la preparación?

Si falla la detección de IronMeat.dll, abre la carpeta de instalación de GOG y comprueba que Iron Meat_Data y MonoBleedingEdge estén juntas dentro de la misma carpeta.

### ¿Dónde encuentro el registro?

Si regresa al menú, revisa ports/ironmeat-pc/log.txt antes de volver a abrirlo. Compara la versión con ironmeat-pc/VERSION REQUERIDA.txt. Al informar de un error, indica tu sistema, en qué paso ocurrió y el último mensaje del registro.

## Licencia

La [licencia MIT](LICENSE) cubre el código original y la documentación de Dani. El juego, sus recursos, las marcas y los componentes de terceros conservan sus propias condiciones.
