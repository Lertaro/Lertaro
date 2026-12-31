<p align="center">
  <img src="../logo.svg" alt="Lertaro logo" width="120">
</p>

# Lertaro

[English](../README.md) | [简体中文](zh-CN.md) | [繁體中文（香港）](zh-HK.md) | [繁體中文（台灣）](zh-TW.md) | [日本語](ja-JP.md) | [한국어](ko-KR.md) | Español

> [!CAUTION]
> **Aviso de seguridad: descarga Lertaro únicamente desde fuentes oficiales.** Por tu seguridad, descarga Lertaro únicamente desde el repositorio oficial, el sitio web oficial y [GitHub Releases](https://github.com/Lertaro/Lertaro/releases). No descargues ni ejecutes archivos provenientes de fuentes o repositorios no verificados.

Lertaro es un buscador de archivos y lanzador de productividad de código abierto para Windows, construido con .NET 10 / WPF. Un índice en segundo plano te ayuda a encontrar archivos, carpetas y aplicaciones, integrando búsqueda, vista previa y navegación de carpetas en tu flujo de trabajo diario.

[Manual de usuario](https://lertaro.github.io/es-ES/user-guide/) · [Manual de desarrollador](https://lertaro.github.io/es-ES/dev-guide/) · [Política de Privacidad](https://lertaro.github.io/es-ES/privacy/) · [Versiones](https://github.com/Lertaro/Lertaro/releases) · [Reportar un problema](https://github.com/Lertaro/Lertaro/issues)

## Características

- **Búsqueda de archivos**: indexa volúmenes NTFS desde la MFT y sigue los cambios de NTFS / ReFS mediante el USN Journal; también admite FAT32 / exFAT y carpetas compartidas de red. Incluye búsqueda difusa, varias palabras clave, filtros por ruta y tipo, y búsqueda por pinyin completo o iniciales para nombres en chino.
- **Búsqueda en contenido de documentos**: el plugin de búsqueda de contenido indexa texto, Markdown, PDF y documentos de Office y muestra fragmentos coincidentes. Configura carpetas vigiladas y busca con `cs palabras clave`.
- **Ventanas y navegación de carpetas**: ventanas de búsqueda rápida, completa e incrustada integradas con los diálogos Abrir/Guardar de Windows, el Explorador de archivos y gestores como Total Commander y Directory Opus, con Salto Rápido y menús de navegación.
- **Acciones de archivos y vista previa**: copiar, mover, renombrar, eliminar y acceder al menú contextual nativo; vista previa integrada de imágenes, texto, audio/vídeo y carpetas, con un puente opcional hacia la aplicación independiente QuickLook.
- **Favoritos y espacios de trabajo**: Inicio Rápido reúne elementos fijados, favoritos e historial. Panel Rápido organiza carpetas, archivos recientes y acciones de arrastrar y soltar en espacios de trabajo que pueden seguir a la aplicación activa.
- **Análisis de espacio en disco**: explora un mapa de árbol (Treemap) del espacio indexado y desciende por carpetas y archivos grandes.
- **Plugins de productividad**: calculadora, búsqueda web, traducción, marcadores e historial del navegador, gestor de procesos, selector de ventanas, comandos personalizados y más. Ampliable con el SDK en C# o el puente para plugins de Flow Launcher.
- **Terminal e integración externa**: `lff` ofrece selección interactiva, consultas para scripts y salida JSON. Abre búsquedas y ajustes mediante `lertaro://`, o activa el servicio opcional compatible con Everything IPC.
- **Transferencias LAN y personalización**: envía archivos, carpetas y texto mediante la implementación integrada del protocolo LocalSend. Personaliza temas, idioma y atajos, y haz copias de seguridad o restaura tu configuración.

La indexación y búsqueda local funcionan sin conexión. La búsqueda web, la traducción y la comprobación de actualizaciones usan internet solo cuando se necesitan; LocalSend utiliza tu red local. El servicio de indexación, la interfaz de escritorio y el proceso auxiliar de integración de ventanas se ejecutan por separado.

## Descarga e instalación

Compatible con **Windows 10 / 11 en x64 y ARM64**. Requiere **.NET 10 Desktop Runtime** de la arquitectura correspondiente. El instalador lo detecta e instala si falta; en la edición portable puedes ejecutar `install-dotnet-runtime.bat`.

Descarga los paquetes oficiales desde [GitHub Releases](https://github.com/Lertaro/Lertaro/releases):

| Arquitectura | Instalador (recomendado) | Portable |
| --- | --- | --- |
| x64 (Intel / AMD) | [Lertaro-Setup.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup.exe) | [Lertaro-Portable.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable.zip) |
| ARM64 (Windows on ARM) | [Lertaro-Setup-arm64.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup-arm64.exe) | [Lertaro-Portable-arm64.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable-arm64.zip) |

Ejecuta el instalador o extrae por completo el ZIP portable y abre `Lertaro.App.exe`. El primer inicio solicita confirmación de administrador para instalar el servicio de indexación. Una vez instalado el servicio, actualizar o eliminar una copia portable también requiere permisos de administrador; ejecuta `portable-cleanup.bat` para quitar el servicio antes de borrar la carpeta. Consulta [Primeros pasos](https://lertaro.github.io/es-ES/user-guide/getting-started).

### Con Scoop

Con [Scoop](https://scoop.sh/) instalado, añade el bucket oficial desde una terminal PowerShell normal:

```powershell
scoop bucket add lertaro https://github.com/Lertaro/Lertaro
```

Después instala desde una **terminal PowerShell como administrador bajo la misma cuenta de usuario**:

```powershell
scoop install --global lertaro/lertaro-np
```

Para actualizar, refresca el bucket y actualiza el paquete desde una terminal de administrador:

```powershell
scoop update
scoop update --global lertaro-np
```

Para desinstalar, usa una terminal de administrador:

```powershell
scoop uninstall --global lertaro-np
```

`lertaro-np` ejecuta el instalador oficial usando la ubicación registrada existente o Program Files por defecto. La carpeta de Scoop almacena el instalador y el registro del paquete. Las actualizaciones conservan el directorio de instalación y la desinstalación mantiene la configuración del usuario. Inicia Lertaro desde el menú Inicio y abre una terminal nueva para usar `lff`.

Scoop, la instalación manual y WinGet comparten una misma instalación, así que elige un único canal para mantenerla. El actualizador interno no actualiza el registro de versión de Scoop. Consulta la [guía de gestores de paquetes](../dev-docs/package-managers.md) (en chino) para el estado en WinGet, reinstalación de la misma versión y registros de instalación.

## Primeros pasos

1. Abre `Lertaro.App.exe` y completa la instalación del servicio. Comprueba el progreso inicial en **Configuración → Estado del servicio** y selecciona unidades o añade carpetas en la configuración del índice.
2. Pulsa dos veces la misma tecla `Ctrl` para abrir la búsqueda rápida. Escribe un nombre de archivo, aplicación o pinyin; selecciona con `↑` / `↓`, pulsa `Enter` para abrir o `Ctrl+Enter` para mostrar su ubicación.
3. Activa y configura extensiones en **Configuración → Plugins**. La búsqueda de contenido requiere configurar primero las carpetas vigiladas.

| Atajo predeterminado | Acción y contexto |
| --- | --- |
| Doble pulsación de `Ctrl` | Mostrar/ocultar búsqueda rápida |
| `Ctrl+F` | Abrir la ventana de búsqueda completa desde la búsqueda rápida |
| `Ctrl+O` | Abrir el menú de acciones en la búsqueda rápida (clic derecho en la ventana completa) |
| `Alt+P` | Alternar el panel de vista previa en ventanas compatibles |
| `Ctrl+G` | Saltar a la carpeta navegada recientemente desde un diálogo de archivos |
| `Ctrl+F2` | Abrir Panel Rápido |

Las consultas de `lff` requieren que Lertaro App esté en ejecución. Marca la opción de añadir a PATH en el instalador (Scoop la activa automáticamente) y abre una nueva terminal:

```powershell
lff --search 'report' --limit 20
```

Más información: [Sintaxis de búsqueda](https://lertaro.github.io/es-ES/user-guide/search-syntax) · [Atajos](https://lertaro.github.io/es-ES/user-guide/hotkeys) · [Línea de comandos](https://lertaro.github.io/es-ES/user-guide/cli) · [Solución de problemas](https://lertaro.github.io/es-ES/user-guide/troubleshooting)

## Compilar desde el código fuente

Instala el SDK de .NET 10 en Windows, descarga el código fuente y ejecuta:

```powershell
git clone https://github.com/Lertaro/Lertaro.git
cd Lertaro
.\build_and_run.bat
```

Este script detiene la aplicación y el servicio en ejecución, compila App, Service, CLI y los plugins, y lanza la compilación de desarrollo.

El empaquetado de versiones usa `make.bat` y requiere además PowerShell 7, Inno Setup 7 de 64 bits y `LERTARO_SIGNING_KEY` correspondiente a la clave pública del actualizador. Genera instaladores, ZIP portables y firmas para ambas arquitecturas en `dist/`. Consulta la [guía de publicación](../dev-docs/gitlab-self-hosted-runner.md) (en chino) para configurarlo y el [manual de desarrollador](https://lertaro.github.io/es-ES/dev-guide/) para crear plugins.

## Comentarios y contribuciones

Se agradecen [Issues](https://github.com/Lertaro/Lertaro/issues) y Pull Requests. Al reportar un error, incluye la versión de la aplicación, la versión y arquitectura de Windows, el método de instalación, los pasos para reproducirlo y los registros relevantes. Consulta la [documentación para mantenedores](../dev-docs/README.md) (en chino) antes de contribuir.

## Licencia

[MIT License](../LICENSE).
