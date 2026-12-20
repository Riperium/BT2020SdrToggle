# BT2020SdrToggle

Utilidad independiente de ColorControl para alternar el flag de colorimetría BT.2020 del AVI InfoFrame usando `NvAPI_Disp_InfoFrameControl`. Usa NvAPIWrapper para detectar e inicializar NVIDIA y llama a la API de InfoFrame con la estructura nativa para conservar intactos los otros bits. No usa `NvAPI_Disp_ColorControl`, no modifica `ColorData` ni activa HDR. El AVI InfoFrame usado aquí es para HDMI.

## Uso

1. [Descarga BT2020SdrToggle-win-x64-v1.3.1.zip](https://github.com/Riperium/BT2020SdrToggle/raw/refs/heads/main/downloads/BT2020SdrToggle-win-x64-v1.3.1.zip) y descomprímelo.
2. Ejecuta `BT2020SdrToggle.exe`; la app queda en el área de notificación junto al reloj.
3. Pulsa **Ctrl+Shift+Alt+B** para alternar el flag BT.2020 y el AVI InfoFrame inicial.
4. Haz doble clic en el icono del tray (o clic derecho → **Abrir**) para mostrar la ventana y elegir una pantalla HDMI NVIDIA. Por defecto se elige la pantalla principal si es HDMI.
5. El icono del tray → **Salir** cierra la app y restaura el AVI InfoFrame inicial si BT.2020 estaba activo.

La X oculta la ventana al tray, no cierra el programa.
Las salidas DisplayPort no aparecen porque no usan el AVI InfoFrame HDMI.
La interfaz está configurada para DPI Per-Monitor V2 y usa una ventana y controles más grandes en escalas altas de Windows.
Al restaurar, la app comprueba que el override siga en BT.2020 antes de modificarlo. Si la app se cierra inesperadamente, guarda el estado anterior en el registro de usuario e intenta recuperarlo al volver a abrirse.

La pantalla y el controlador deben aceptar esta configuración. La app muestra el error de NVAPI si el controlador rechaza el cambio. Compilada para Windows x64; requiere un controlador NVIDIA compatible.

## Compilar desde el código

Requiere .NET SDK 10 y acceso a NuGet para restaurar `NvAPIWrapper.Net`.

```powershell
dotnet run
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
