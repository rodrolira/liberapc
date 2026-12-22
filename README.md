# LiberaPC

Aplicación para Windows 10 y 11 que analiza el disco y ayuda a liberar espacio sin poner en riesgo tus archivos.

## Qué hace

| Pestaña | Contenido |
|---|---|
| Resumen | Espacio de tus discos, lo recuperable, el historial, un acceso al almacenamiento de Windows y todos los elementos juntos para limpiarlos de una vez |
| Temporales | Archivos temporales de más de 3 días, informes de errores, Papelera, sombreadores de NVIDIA y DirectX, y caché de Discord |
| Desarrollo | Cachés de npm, pnpm, pip, uv, NuGet, Gradle, VS Code, Electron y node-gyp, versiones antiguas de Playwright, navegadores de Puppeteer y modelos de Hugging Face; el disco de Linux (WSL), solo informativo |
| Docker | Uso real frente al tamaño del disco virtual, caché de compilación y guía para compactar |
| Claude | Tamaño de cada carpeta; solo permite limpiar cachés y registros |
| Programas | Tamaño, fecha de instalación, último inicio registrado y desinstalador oficial |
| Archivos grandes | Los 50 mayores, con un botón para abrir su ubicación |

Cada elemento lleva una etiqueta y una frase que explica qué pasa si lo borras:

- **SEGURO**: se vuelve a crear o descargar solo.
- **REVISAR**: léelo antes de decidir.
- **PROTEGIDO**: LiberaPC no lo borra ni lo desinstala.

## Cómo se usa

1. Abre `LiberaPC.exe` y pulsa **Analizar**. Solo lee. En **Programas** y **Archivos grandes**, usa el botón de búsqueda de la propia pestaña.
2. Marca lo que quieras limpiar, en **Resumen** o en cada pestaña. **Seleccionar lo seguro** marca solo los elementos con la etiqueta SEGURO.
3. Pulsa **Simular limpieza**. El modo simulación está activado por defecto y no borra nada.
4. Si estás conforme, desactiva la simulación y pulsa **Borrar selección…**. Verás un resumen y tendrás que confirmarlo.

Las cachés se borran definitivamente, sin pasar por la Papelera. Cierra antes los programas relacionados: lo que esté en uso se salta.

Cada limpieza, real o simulada, se anota en `%LOCALAPPDATA%\LiberaPC\registros`. Si la app falla, el detalle queda en `errores.txt`, en esa misma carpeta; no se envía a ninguna parte.

## Seguridad

- Solo borra dentro de una lista de carpetas permitidas y comprueba la ruta real justo antes. No sigue enlaces.
- No borra Documentos, repositorios Git, proyectos de Ableton, librerías de sonido, plugins, contraseñas, cookies, `.env` ni claves.
- Esas reglas valen para lo que borra LiberaPC archivo por archivo. Vaciar la Papelera elimina todo su contenido, y los comandos oficiales (`npm`, `uv`…) borran su propia caché completa.
- Nunca borra volúmenes de Docker ni su disco virtual, ni los discos de Linux (WSL), ni la configuración, skills, memoria o conversaciones de Claude.
- No pide permisos de administrador. Si un desinstalador los necesita, los pide él.
- No se conecta a Internet. Los comandos oficiales que ejecuta, como `npm`, son programas aparte.

## Límites

- El espacio recuperable es un máximo estimado.
- Limpiar la caché de Docker no devuelve espacio a Windows hasta compactar su disco con la guía.
- La hibernación (`hiberfil.sys`) solo se explica: para recuperar su espacio, el comando lo ejecutas tú.
- El último inicio de un programa solo aparece si Windows lo registró; si no, pone «desconocido».
- Los programas de audio y los controladores se reconocen por su nombre: revisa la lista antes de desinstalar.

## Compilar

Hace falta el SDK de .NET 10. La aplicación no usa paquetes NuGet; las pruebas usan MSTest.

```powershell
dotnet build
dotnet test
dotnet run --project src/LiberaPC.App
```

Para crear el `.exe` en la carpeta `publish`:

```powershell
dotnet publish src/LiberaPC.App -o publish
```

Es un solo archivo y necesita [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).

## Licencia

[MIT](LICENSE).
