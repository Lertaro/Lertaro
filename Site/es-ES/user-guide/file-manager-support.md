# Exploradores de archivos compatibles e integración de diálogos

Lertaro funciona tanto como lanzador independiente como incrustado en el Explorador de Windows, exploradores de terceros y cuadros de diálogo de software, agilizando la apertura, guardado y navegación de carpetas.

## 1. Tres capacidades principales de integración

En función de las características de la ventana anfitriona, Lertaro ofrece hasta tres funciones de integración:

- **Búsqueda incrustada (Inline Search)**: La barra de búsqueda rápida de Lertaro se incrusta en la parte superior de la ventana o dentro del diálogo, permitiendo buscar en el directorio actual o globalmente sin cambiar de contexto. Aparece en cuanto escribes una letra o un dígito en una lista de archivos compatible, y se lleva ese primer carácter a su propio cuadro.
- **Navegación rápida (Quick Navigation)**: Haz clic central (o doble clic izquierdo si lo activas, **desactivado de forma predeterminada**) en zonas vacías o en el logotipo incrustado para desplegar un menú de Navegación rápida con carpetas abiertas, favoritos, historial y categorías personalizadas. Los exploradores de terceros solo admiten el clic central.
- **Detección de ruta activa (Active Path Detection)**: Reconoce en tiempo real el directorio físico abierto en la ventana anfitriona, limitando automáticamente el ámbito de búsqueda y resolviendo rutas relativas.

> [!TIP]
> Una tarjeta incrustada acoplada en un diálogo de archivos **deja el teclado en el lado del diálogo** a propósito, así que escribir sigue funcionando exactamente igual que antes. Una doble pulsación de `Ctrl` (o el atajo de invocación que configures) mueve el cursor a la tarjeta, y vuelve a pulsarlo con la tarjeta vacía para devolver el foco. Consulta la sección "Invocación y traspaso del foco en la Ventana incrustada" de [**Atajos de teclado**](./hotkeys).

## 2. Componentes nativos de Windows (Integrados de serie)

Compatibles directamente con el motor central de Lertaro sin necesidad de plugins adicionales:

| Tipo de ventana anfitriona | Búsqueda incrustada | Activador de Navegación rápida | Detección de ruta activa |
| :--- | :--- | :--- | :--- |
| **Explorador de archivos de Windows** | Compatible | Clic central en zonas vacías, o doble clic izquierdo una vez activado | Compatible |
| **Diálogos modernos de Abrir/Guardar** | Compatible (Incrustado directamente) | Clic central, o clic izquierdo en el logotipo incrustado | Si se puede leer la barra de direcciones |
| **Diálogos clásicos de Abrir/Guardar** | Compatible | Clic central, o clic izquierdo en el logotipo incrustado | — |
| **Selectores de carpetas modernos y clásicos** | Compatible | Clic central, o clic izquierdo en el logotipo incrustado | Selectores modernos con barra de direcciones legible |

> [!NOTE]
> La navegación rápida lleva el diálogo a la carpeta elegida. Los diálogos modernos también permiten leer la ruta actual en la barra de direcciones. Si buscas un nombre de archivo en un selector de carpetas, el grupo `Carpetas con archivos coincidentes` muestra cada carpeta una sola vez. Selecciónala para ir a ella sin abrir el archivo.

## 3. Exploradores de terceros profesionales (Plugins opcionales)

Para usuarios avanzados que utilicen exploradores de terceros, Lertaro ofrece plugins de integración dedicados. Actívalos en [**Configuración → Plugins**](./settings/plugins) y configura la Búsqueda incrustada y la Navegación rápida por separado:

| Explorador de archivos | Búsqueda incrustada | Activador de Navegación rápida | Detección de ruta activa | Tecnología y protocolo de comunicación |
| :--- | :--- | :--- | :--- | :--- |
| **Directory Opus** | Compatible | Clic central en la lista de archivos | Compatible | API remota oficial `WM_COPYDATA` |
| **Total Commander** | Compatible | Clic central en la lista de archivos | Compatible | Protocolo de mensajes `WM_COPYDATA` |
| **XYplorer** | Compatible | Clic central en la lista de archivos | Compatible | Comunicación dedicada entre procesos |
| **Files** | Compatible | Clic central en la lista de archivos | Compatible | Marco Windows UI Automation |
| **One Commander** | Compatible | Clic central en la lista de archivos | Compatible | Marco Windows UI Automation |
| **xplorer²** | Compatible | Clic central en la lista de archivos | Compatible | Mensajes Win32 de ventana y barra de direcciones |
| **Arke** | Compatible | Clic central en la lista de archivos | Compatible | API `WM_COPYDATA` |
| **tessoa** | Compatible (activación al escribir desactivada por defecto en el plugin) | Clic central en la lista de archivos | Compatible | Tubería con nombre local (`tessoa.q.<pid>`) |
| **Bulk Rename Utility** | Compatible | Clic central en el árbol de carpetas o lista de archivos | Compatible | Controles Win32 y accesibilidad |

### Integración con Directory Opus

- **Columna de tamaño recursivo (Lertaro Tamaño)**: Al activar "Habilitar columna de tamaño Lertaro", se instala una columna de script personalizada en Directory Opus. Lee los tamaños recursivos directamente del índice en memoria de Lertaro sin volver a escanear el disco.
- **Guardado permanente**: Tras añadir la columna "Lertaro Tamaño", haz clic en **Carpeta → Formato de carpetas → Guardar → Guardar formato para todas las carpetas**.

### Integración exclusiva de Arke

- **Grupos de Navegación Rápida**: al hacer clic central en Arke, el menú añade dos grupos: los favoritos de Arke (con los nombres personalizados, leídos de la propia configuración de Arke) y su lista de comandos, que se ejecutan en la ventana activa con la misma API.
- **Menú de acciones**: haz clic derecho en un resultado y elige **Abrir en Arke** para carpetas o **Ubicar en Arke** para abrir la carpeta contenedora con el elemento seleccionado.
- **Sincronización de selección**: al moverte por los resultados en línea, se resalta el mismo elemento en la lista de Arke. La API de Arke no tiene una petición de solo selección, así que solo se aplica a elementos que la carpeta activa ya muestra, y el teclado vuelve al cuadro en línea tras cada paso.

### Servicio de compatibilidad con Everything (IPC)

En [**Configuración → General → Sistema**](./settings/general#_1-sistema), activa **Habilitar servicio de compatibilidad Everything (IPC)** para emular la interfaz Win32 IPC de Everything. Herramientas como Directory Opus, Total Commander y Flow Launcher pueden consultar el índice en memoria de Lertaro mediante sus plugins existentes de Everything.

## 4. Diálogos personalizados de software (Plugins dedicados)

Muchos programas profesionales emplean ventanas propias en lugar de los diálogos nativos de Windows. Lertaro proporciona plugins dedicados para estas aplicaciones:

| Aplicación y tipo de diálogo | Búsqueda incrustada | Activador de Navegación rápida | Notas de integración |
| :--- | :--- | :--- | :--- |
| Diálogos Abrir/Guardar de **WPS Office** | Compatible | Clic central o clic en el logotipo | Compatible con WPS Writer, Spreadsheets, Presentation y PDF |
| Diálogo de extracción de **WinRAR** | Compatible | Clic central o clic en el logotipo | Selección del directorio de destino |
| Diálogo de extracción de **Bandizip** | Compatible | Clic central o clic en el logotipo | Especificación de la carpeta de extracción |
| Diálogo de adición de archivos de **Bandizip** | Compatible | Clic central o clic en el logotipo | Selección de archivos fuente |
| Diálogos Abrir/Guardar de **AutoCAD** | Compatible | Clic central o clic en el logotipo | Optimizado para el almacenamiento y consulta de planos CAD |

Desde Lertaro v5.14.7 se admiten los diálogos de extracción y de adición de archivos de Bandizip 8. La detección depende de los controles de la ventana y puede verse afectada por cambios de diseño en versiones posteriores.
