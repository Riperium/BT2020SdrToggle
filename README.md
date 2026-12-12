# BT2020SdrToggle

Utilidad independiente de ColorControl para alternar la colorimetría de una salida NVIDIA entre su valor inicial y BT.2020 RGB. No cambia ni activa HDR.

## Uso

1. [Descarga BT2020SdrToggle-win-x64-v1.0.1.zip](https://github.com/Riperium/BT2020SdrToggle/raw/refs/heads/main/downloads/BT2020SdrToggle-win-x64-v1.0.1.zip) y descomprímelo.
2. Ejecuta `BT2020SdrToggle.exe`.
3. Selecciona la pantalla NVIDIA y pulsa **Enviar BT.2020 RGB**.
4. Pulsa **Restaurar normal** para recuperar la colorimetría que tenía esa pantalla al iniciar la app. Al cerrar la app también se restaura si quedó modificada.

La pantalla y el controlador deben aceptar esta configuración. La app muestra el error de NVAPI si el controlador rechaza el cambio. Compilada para Windows x64; requiere un controlador NVIDIA compatible.

## Compilar desde el código

Requiere .NET SDK 10 y acceso a NuGet para restaurar `NvAPIWrapper.Net`.

```powershell
dotnet run
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
