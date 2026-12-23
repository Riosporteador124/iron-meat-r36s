# Iron Meat · R36S

![Iron Meat · Dani](iron-meat.png)

**[Descargar iron-meat-r36s.zip](https://github.com/Riosporteador124/iron-meat-r36s/releases/download/r36s-2026-12-23/iron-meat-r36s.zip)** · [Releases](https://github.com/Riosporteador124/iron-meat-r36s/releases) · [SHA-256](SHA256SUMS.txt)

**Probado por Dani en dArkOSRE, dArkOSClone, dArkOSEN y ArkOSClone.**

Adquiere [Iron Meat en GOG](https://www.gog.com/es/game/iron_meat). Necesitas tu propia copia original. El ZIP del adaptador no incluye el juego.

**Versión requerida** · GOG para Windows · Unity 6000.0.49f1 · IronMeat.dll

> **Antes de empezar** · Guarda los originales en tu PC. Tras verificar la instalación, la consola elimina los archivos usados de gamedata. Conserva ironmeat-pc/saves/ para proteger tus partidas.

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

## Controles

- R3 muestra u oculta los FPS.
- Select + Start cancela la preparación o sale del juego.

## Cómo se adaptó

El adaptador convierte los datos y los shaders de Unity. El programa de inicio usa ARMv7 sobre Linux ARM64 con SDL2 de 32 bits, EGL, OpenGL ES y ALSA. Ajusta la resolución interna a las proporciones de la pantalla.

## Rendimiento

Promedios por escena de 58,4 FPS en Moon, 53,2 en Forest, 46,8 en el jefe Tanque y 32,9 en combate denso en City.

## Si no arranca

Revisa la versión de PC, el espacio disponible y los nombres de archivo en `ironmeat-pc/VERSION REQUERIDA.txt`. Para reinstalar, vuelve a copiar los originales desde el PC.
