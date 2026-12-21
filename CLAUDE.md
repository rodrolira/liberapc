# LiberaPC

App de escritorio para Windows 10/11 (C#, WPF, MVVM, .NET 10) que analiza el disco y libera espacio de forma segura. Interfaz en español.

## Reglas de seguridad (prioridad sobre todo lo demás)

1. Analizar nunca modifica nada.
2. Nada se borra sin selección, resumen con el espacio estimado y confirmación.
3. El modo simulación está activado por defecto.
4. Solo se borra dentro de rutas permitidas, validando la ruta real justo antes. No se siguen enlaces simbólicos ni junctions.
5. Nunca tocar: Windows (salvo temporales permitidos), registro, controladores, Documentos, carpetas con `.git`, proyectos de Ableton, librerías de sonido, plugins VST, contraseñas, cookies, `.env` ni claves.
6. Los archivos personales van a la Papelera. Las cachés se borran definitivamente, avisándolo antes.
7. Si un archivo está en uso o sin permiso: saltarlo, registrarlo y seguir.
8. Funciona sin administrador; la elevación se pide solo para la acción que la necesite.

Además:
- Nunca borrar volúmenes de Docker ni `docker_data.vhdx`.
- Nunca borrar configuración, credenciales, skills, memoria ni conversaciones de Claude. `ClaudeCatalog` protege todo lo que no reconoce, y `%LOCALAPPDATA%\Claude-Data` es solo informativa.
- Docker: consultar sin iniciarlo, y siempre con contexto y constructor `desktop-linux` explícitos.

## Cómo se aplican en el código

- `SafeCleaner` (`src/LiberaPC.Core/Safety`) es la **única** clase que borra archivos por su cuenta. Las otras dos vías, comandos oficiales y vaciar la Papelera, pasan siempre por `CleanupService`. No usar `File.Delete` ni `Directory.Delete` en Core o App.
- `Uninstaller` solo abre el desinstalador oficial, con confirmación. Nunca acepta intérpretes ni ejecutables de Windows (salvo `msiexec /X{GUID}`), ni programas protegidos por `ProgramRules`.
- `PathGuard` decide qué se puede borrar y `SafetyRules` contiene lo protegido. Lo protegido siempre gana. No relajar una regla para que pase una prueba.
- Flujo: `Analyze` crea un `CleanPlan`; `Execute` lo simula, o lo borra solo con `simulate: false, confirmed: true`.
- Los comandos oficiales (`npm`, `uv`…) borran por su cuenta: indicarles siempre la carpeta de forma explícita (`--cache`, `--cache-dir`, variable de entorno) y validarla justo antes.

## Desarrollo y pruebas

- Las pruebas usan solo carpetas creadas con `TestFolder`, nunca archivos reales.
- No ejecutar limpiezas reales en este PC durante el desarrollo.
- Sin paquetes NuGet en Core ni App; MSTest solo en Tests. Preguntar antes de instalar algo.
- Se trabaja por etapas: compilar, probar, hacer commit y esperar el OK.

## Comandos

```powershell
dotnet build
dotnet test
dotnet run --project src/LiberaPC.App
dotnet publish src/LiberaPC.App -o publish   # crea publish/LiberaPC.exe
```
