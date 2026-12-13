# BT2020SdrToggle

Utilidad independiente de ColorControl para alternar la colorimetría de una salida NVIDIA entre su valor inicial y BT.2020 RGB. No cambia ni activa HDR.

## Uso

1. [Descarga BT2020SdrToggle-win-x64-v1.0.2.zip](https://github.com/Riperium/BT2020SdrToggle/raw/refs/heads/main/downloads/BT2020SdrToggle-win-x64-v1.0.2.zip) y descomprímelo.
2. Ejecuta `BT2020SdrToggle.exe`; la app queda en el área de notificación junto al reloj.
3. Pulsa **Ctrl+Shift+Alt+B** para alternar entre BT.2020 RGB y la colorimetría inicial.
4. Haz doble clic en el icono del tray (o clic derecho → **Abrir**) para mostrar la ventana y elegir la pantalla. Por defecto se elige la pantalla principal.
5. El icono del tray → **Salir** cierra la app y restaura la colorimetría inicial si BT.2020 estaba activo.

La X oculta la ventana al tray, no cierra el programa.

La pantalla y el controlador deben aceptar esta configuración. La app muestra el error de NVAPI si el controlador rechaza el cambio. Compilada para Windows x64; requiere un controlador NVIDIA compatible.

## Compilar desde el código

Requiere .NET SDK 10 y acceso a NuGet para restaurar `NvAPIWrapper.Net`.

```powershell
dotnet run
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
