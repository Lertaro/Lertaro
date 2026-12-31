# Política de Privacidad

Última actualización: 31 de diciembre de 2026

Esta Política de Privacidad explica cómo el proyecto Lertaro («Lertaro», «nosotros») trata la información cuando utilizas la aplicación de escritorio Lertaro para Windows, sus componentes y plugins incluidos y la herramienta de diagnóstico opcional `get_dump_full`. Se aplica a todas las formas de distribución (instalador, portable, Scoop y WinGet), a todos los idiomas admitidos y a todos los componentes: la aplicación de escritorio, el servicio de indexación en segundo plano, el proceso auxiliar de enlace y la herramienta de línea de comandos `lff`.

Esta política se publica en <https://lertaro.github.io/es-ES/privacy/>. Las preguntas o solicitudes relacionadas con la privacidad pueden plantearse en el sistema público de incidencias <https://github.com/Lertaro/Lertaro/issues>; no incluyas información personal sensible en una incidencia pública.

## 1. Resumen

- Lertaro no tiene cuentas de usuario, telemetría, analítica, publicidad ni sincronización en la nube. No operamos ningún servidor que reciba tus consultas de búsqueda, el índice de archivos, el historial, los favoritos, los espacios de trabajo ni el contenido de tus documentos.
- Los índices, el historial, los favoritos, los espacios de trabajo, las cachés, la configuración, los registros y los datos de los plugins se almacenan en tu dispositivo. En la edición portable se guardan en la carpeta `Data` junto al ejecutable. Solo salen de tu dispositivo cuando decides compartirlos o utilizar una función que envía una entrada concreta a un tercero.
- Las conexiones de red solo se producen para comprobar actualizaciones (activado por defecto y se puede desactivar), para las funciones en línea que invocas (sugerencias de búsqueda web, traducción, catálogo y descargas de plugins de Flow Launcher), para abrir enlaces en el navegador y para LocalSend en tu red local (desactivado por defecto).
- La herramienta de diagnóstico `get_dump_full` es un programa independiente que ejecutas manualmente. Solo recopila datos de diagnóstico localmente después de que lo confirmes, nunca sube nada por sí sola y su paquete solo se comparte si decides enviarlo. Consulta la sección 4.

## 2. Datos almacenados en tu dispositivo

### 2.1 Índice de nombres de archivo y metadatos

- **Qué se indexa:** nombres de archivos y carpetas, rutas completas, estructura de directorios, tamaños, marcas de tiempo, identificadores de volumen y de archivo, metadatos del diario USN y alias de búsqueda generados (por ejemplo, variantes de nombre en pinyin y con acentos). El índice de nombres de archivo no almacena el contenido de los archivos.
- **Alcance:** las unidades locales que actives (NTFS / ReFS mediante MFT y el diario de cambios USN; FAT32 / exFAT mediante vigilancia del sistema de archivos), además de los recursos compartidos de red (SMB / NAS), las distribuciones WSL y las carpetas independientes que añadas. Los índices de red, WSL y carpetas independientes se crean mediante sondeo programado o bajo demanda.
- **Exclusiones:** las reglas de exclusión ocultan los elementos coincidentes en los resultados de búsqueda e impiden que el recorrido de red, WSL y carpetas independientes descienda por rutas excluidas. Un volumen local activado se sigue recorriendo por completo, por lo que una exclusión oculta resultados en lugar de omitir el análisis.
- **Almacenamiento:** las instantáneas del índice de unidades locales se guardan en el directorio de datos de la máquina (`%ProgramData%\Lertaro\indexes` en el instalador; `Data\Machine\indexes` en la edición portable). Las cachés de red, WSL y carpetas independientes se guardan en el directorio de datos del usuario (`%LocalAppData%\Lertaro\indexes`; en portable, `Data\Users\<SID hash>\indexes`). Las instantáneas se conservan entre reinicios para acelerar el arranque; el índice activo lo mantiene en memoria el servicio en segundo plano.

### 2.2 Índice de contenido de documentos (plugin de Búsqueda de contenido)

- La indexación de contenido no analiza nada hasta que añades al menos una carpeta supervisada en la configuración del plugin.
- El plugin extrae texto de los archivos de las carpetas supervisadas cuya extensión coincide con la lista configurada (por defecto: `txt`, `md`, `pdf`, `docx`, `docm`, `pptx`, `pptm`, `xlsx`, `xlsm`, `csv`), incluido el texto de las páginas de PDF y los valores de formularios rellenables. Respeta el límite de tamaño por archivo (10 MB por defecto), el límite de tamaño del índice (5120 MB por defecto; `0` significa ilimitado) y tus patrones de rutas excluidas.
- El texto extraído y los metadatos (ruta, tamaño, fecha de modificación, hash del contenido, estado de indexación y contador de archivos ausentes) se guardan en una base de datos SQLite de texto completo local en `<UserData>\ContentIndex\content_index.db` (en portable: `Data\Users\<SID hash>\ContentIndex\content_index.db`).
- El texto extraído permanece en disco hasta que el archivo de origen cambia o se elimina (las entradas ausentes se purgan tras varias exploraciones sin encontrarlas), hasta que usas **Borrar índice** o **Reconstruir índice**, o hasta que eliminas el directorio de datos.

### 2.3 Historial y asociaciones aprendidas

- **Historial de búsqueda** (`search-history.json`): la ruta de cada archivo, carpeta o aplicación abierta desde la búsqueda, la palabra clave usada, la marca de tiempo, el número de aperturas y una puntuación de clasificación. La puntuación decae con una vida media de 90 días para la clasificación, pero los registros no caducan automáticamente. Cada palabra clave conserva hasta 20 destinos recientes.
- **Asociaciones de consulta** (`search-query-associations.json`): asociaciones consulta → ruta aprendidas cuando la misma consulta normalizada abre un resultado al menos tres veces, con marca de tiempo y recuento.
- **Historial de palabras clave** (`keyword-history.txt`): consultas que ejecutas o usas para abrir la ventana completa, con sus recuentos, hasta 2000 entradas.
- **Historial de carpetas de diálogo** (`dialog-folder-history.json`): carpetas visitadas recientemente por cada programa de diálogo de archivos, hasta 10 por programa (el límite de visualización por defecto es 5).
- El historial de búsqueda, el historial de palabras clave y el historial de carpetas de diálogo tienen sus propios interruptores en Configuración. Desactivar un interruptor impide añadir entradas nuevas, pero las existentes aún pueden actualizar sus recuentos para la limpieza y la clasificación, tal como se describe en el manual de usuario. Puedes eliminar entradas individuales, borrar las que tengan como máximo N usos o borrarlas todas.

### 2.4 Favoritos, espacios de trabajo, inicio rápido, configuración y copias de seguridad

- `user-settings.json` almacena los favoritos (nombre visible, ruta local o URL, atajo opcional), los espacios de trabajo del Panel rápido (nombres, carpetas de origen, asociaciones de procesos, filtros, preferencias de visualización), los elementos de Inicio rápido, la configuración de LocalSend (alias del dispositivo, puerto, carpeta de descarga, PIN de recepción opcional, huella del dispositivo, show token), las preferencias de actualización y los tokens opcionales de GitHub / GitLab, los ámbitos y reglas de indexación, los atajos de teclado, el idioma y el tema, la activación de plugins y los interruptores del historial.
- `plugin-settings.json` almacena la configuración de los plugins, como los motores de búsqueda web y las plantillas de URL personalizadas, el activador de traducción, las carpetas, extensiones, límites y exclusiones de la búsqueda de contenido, las rutas de perfiles de navegador y la lista de bloqueo, y la configuración del puente de Flow Launcher.
- `machine-settings.json` almacena las unidades locales activadas y el nivel de registro del servicio.
- Los datos de los plugins se guardan en el directorio de datos del usuario: recordatorios del calendario (`Calendar\reminders.json`), datos del puente de Flow Launcher (`FlowData\Settings`, `FlowData\Caches`, `FlowData\Plugins` y los entornos de ejecución integrados de Python / Node.js) y cualquier archivo que cree un plugin allí.
- Los archivos de configuración conservan hasta cinco copias de seguridad rotativas (`.bak.1` a `.bak.5`), y algunos almacenes guardan una copia `.bak`. También pueden permanecer archivos de rotación antiguos o heredados.
- Los tokens de actualización se cifran en el archivo de configuración con una clave integrada en la aplicación. Esto evita el almacenamiento en texto plano, pero no es un almacén de secretos protegido por hardware, así que no reutilices un token que también uses para otras cuentas sensibles.
- El ZIP de exportación de configuración (`lertaro-settings.zip`) solo se crea cuando lo solicitas y se guarda donde elijas. Contiene tu configuración, la configuración de plugins, los datos de Calendario y Flow, y los archivos de plugins de Flow solo si decides incluirlos explícitamente. No está cifrado.

### 2.5 Registros y artefactos de diagnóstico

- Lertaro escribe `app.log` y `hook.log` en la carpeta `logs` de los datos del usuario, y `service.log` en la carpeta `logs` de los datos de la máquina. Cada archivo de registro tiene un límite de aproximadamente 1 MiB y se trunca al rotar o reiniciarse. Los registros pueden contener marcas de tiempo, rutas de archivos, nombres de ventanas o procesos, consultas de búsqueda en nivel Debug, argumentos de acciones ejecutadas, mensajes de error, URL de actualización, mensajes de plugins y, de LocalSend, el alias del dispositivo, la huella, las direcciones de pares o las rutas de archivos recibidos. Los registros nunca se suben automáticamente. Puedes verlos, filtrarlos y borrarlos en **Configuración → Estado del servicio**, y cambiar el nivel de registro en **Configuración → General**.
- Puede escribirse `%TEMP%\Lertaro\repair.log` cuando la aplicación repara los permisos del directorio de datos. `update-result.json`, junto a la instalación, registra el resultado del último intento de actualización, y el marcador `update-relaunch` del directorio de datos compartido coordina el reinicio tras una actualización.
- **Exportar los detalles de clasificación de esta página** es una acción iniciada por el usuario que escribe un archivo de texto plano con la consulta, los nombres de los resultados mostrados y las rutas. Esa función no registra nada en segundo plano.

### 2.6 Caché de recursos compartidos de red y carpetas

- Los índices de recursos compartidos de red, WSL y carpetas independientes se almacenan en caché como archivos `.idx` en la carpeta `indexes` de los datos del usuario, con el hash SHA-256 de la ruta UNC (o el valor de reserva de la letra de unidad) como clave. Contienen nombres, rutas, estructura de árbol y metadatos. Quitar la unidad, el recurso compartido o la carpeta, reconstruir su índice o eliminar el directorio de datos elimina la caché correspondiente.

### 2.7 Datos de LocalSend (desactivado por defecto)

- LocalSend está desactivado hasta que lo activas en **Configuración → LocalSend**. Cuando se activa, Lertaro guarda un alias de dispositivo (por defecto el nombre del equipo, editable), una huella de dispositivo aleatoria, un certificado TLS autofirmado y su clave privada (`localsend.pfx` en el directorio de datos del usuario) y la configuración de LocalSend (incluidos el PIN de recepción opcional y el show token) en `user-settings.json`.
- Los datos de descubrimiento de dispositivos y las sesiones de transferencia se mantienen en memoria. Los archivos recibidos se escriben en la carpeta de guardado configurada (por defecto, tu carpeta Descargas) y permanecen allí hasta que los elimines. LocalSend solo usa tu red local y no contacta con servidores de Lertaro ni con internet.

### 2.8 Datos del navegador, portapapeles y otras lecturas locales

- El plugin **Marcadores e historial del navegador** lee en modo de solo lectura las carpetas de perfil de navegador que configures (por defecto, las ubicaciones estándar de Edge, Chrome y Firefox). Los marcadores, el historial y los iconos se almacenan en caché solo en memoria y no se copian al almacenamiento propio de Lertaro. Puedes cambiar las rutas de perfil, establecer una lista de bloqueo, desactivar la indexación de marcadores o historial, o desactivar el plugin.
- Otros plugins integrados leen los datos locales necesarios para sus funciones, como la configuración y los favoritos del gestor de archivos, los procesos en ejecución y los títulos de ventana, las rutas de aplicaciones instaladas, los dispositivos de audio y los recordatorios del calendario. Las vistas previas y miniaturas leen el archivo seleccionado bajo demanda, y el puente opcional de QuickLook entrega la ruta del archivo a la aplicación QuickLook.
- El autorrelleno del portapapeles está desactivado por defecto. Cuando se activa, el texto que hay en el portapapeles se lee al abrir la ventana de Búsqueda rápida y se usa como consulta de búsqueda. Esa función no almacena el portapapeles por separado, pero una consulta ejecutada puede entrar en el historial de palabras clave, y las funciones en línea pueden enviarla como se describe en la sección 3.

### 2.9 Dónde se almacenan los datos

- **Instalador:** datos por usuario en `%LocalAppData%\Lertaro`; datos de toda la máquina en `%ProgramData%\Lertaro` (los escribe el servicio en segundo plano).
- **Portable:** datos por usuario en `Data\Users\<SID hash>` y datos de toda la máquina en `Data\Machine`, junto al ejecutable. Una copia portable sin carpeta `Data` puede reutilizar los directorios de datos de una instalación existente por compatibilidad.
- El directorio de datos del usuario se puede trasladar a otro disco fijo local mediante una unión o un vínculo simbólico. Los vínculos dentro de la raíz de datos se rechazan. Desinstalar Lertaro elimina el programa, el servicio, la entrada de inicio, el registro de URI y la entrada de PATH, pero no elimina los directorios de datos; bórralos manualmente para una eliminación completa.

## 3. Funciones de red y terceros encargados del tratamiento

Lertaro no envía telemetría, analítica, identificadores publicitarios ni informes de errores. Las funciones siguientes son las únicas que se conectan a la red. Cuando un tercero recibe una solicitud, también recibe información estándar de red como tu dirección IP, la hora de la solicitud y las cabeceras HTTP, y se aplica su propia política de privacidad.

### 3.1 Comprobación de actualizaciones y actualizaciones

- La comprobación de actualizaciones está activada por defecto («Buscar actualizaciones al iniciar»). Puedes desactivarla en **Configuración → General → Sistema** y también comprobarlas manualmente en **Configuración → Acerca de**.
- La comprobación envía solicitudes HTTPS GET a `https://api.github.com/repos/Lertaro/Lertaro/releases/latest` y, solo si has configurado un token de GitLab, a `https://gitlab.com/api/v4/projects/Mikachu2333%2Flertaro/releases/permalink/latest`. La solicitud incluye el User-Agent `Lertaro/1.0.0`. Si configuras un token opcional de GitHub o GitLab, solo se envía al host original y nunca a un espejo de descarga.
- Cuando hay una versión más reciente, Lertaro descarga el ZIP portable y su firma separada (`.sig`) desde los recursos de la versión. Las descargas de GitHub pueden probar primero hasta tres prefijos de espejo que configures. El paquete se prepara en `%TEMP%\LertaroUpdate-<aleatorio>`, se verifica con una clave pública ECDSA P-256 integrada tanto en la aplicación como en el servicio elevado y luego se instala. La carpeta de preparación se elimina después.
- Las actualizaciones silenciosas en el sitio están desactivadas por defecto («Actualizaciones silenciosas en el sitio»). Cuando las activas y la aplicación se ejecuta como administrador con el servicio instalado en la ruta actual, una versión nueva se descarga e instala sin preguntar. En caso contrario, Lertaro te avisa y te permite actualizar desde la página Acerca de o abrir la página de GitHub Releases en el navegador.
- Lertaro no envía ningún identificador de instalación, identificador de máquina ni datos de uso en las solicitudes de actualización.

### 3.2 Plugin de Búsqueda web

- La búsqueda web solo se ejecuta cuando escribes una palabra clave de activación configurada y una consulta. Para los motores integrados (Baidu, Google, Bing, GitHub, Wikipedia, YouTube), Lertaro espera unos 200 ms tras dejar de escribir y envía la consulta al punto de sugerencias de ese motor (GitHub no tiene punto de sugerencias). Las sugerencias se almacenan en caché solo en memoria.
- Pulsar Intro abre la URL de búsqueda en tu navegador predeterminado. El motor de búsqueda y el navegador reciben entonces la consulta según sus propias políticas. Las fuentes de búsqueda personalizadas usan las plantillas de URL que configures. Puedes editar o quitar motores, o desactivar el plugin.

### 3.3 Plugin de Traducción

- La traducción solo se ejecuta cuando escribes el activador configurado (`tr` por defecto) seguido de texto. Tras un breve retardo de unos 150 ms, el texto (como matriz JSON) y el idioma de destino se envían mediante HTTPS POST al punto de traducción de Microsoft Edge en `https://edge.microsoft.com/translate/translatetext` (`isEnterpriseClient=false`, `to=<language>`). La solicitud incluye un User-Agent similar al de un navegador y tu dirección IP.
- Como las solicitudes se agrupan mientras escribes, puede enviarse texto parcial a medida que sigues escribiendo. Las traducciones y los fallos se almacenan en caché solo en memoria (hasta 256 entradas) y no se escriben en disco. Desactiva el plugin o cambia su activador si no quieres enviar texto a este servicio.

### 3.4 Puente de Flow Launcher (plugins de la comunidad)

- El catálogo en línea de Flow Launcher solo se obtiene cuando usas los comandos `flow` de instalación, actualización o lista en línea. Lertaro descarga el manifiesto de plugins de la comunidad desde las CDN de jsDelivr o `raw.githubusercontent.com` (`Flow-Launcher/Flow.Launcher.PluginsManifest`).
- Al instalar o actualizar un plugin, se descarga el ZIP del plugin desde la dirección indicada en ese manifiesto (un host de terceros) a una carpeta temporal, se extrae en `FlowData\Plugins` y se eliminan los archivos temporales.
- Para ejecutar plugins de Python o Node.js, el puente puede descargar un entorno de Python 3.12.7 integrado desde `python.org`, un entorno de Node.js v20.18.0 desde `nodejs.org` y `get-pip.py` desde `bootstrap.pypa.io`, y luego ejecutar `pip` o `npm` para instalar las dependencias del plugin desde registros públicos de paquetes en `FlowData`. Esos hosts reciben tu dirección IP y las cabeceras de la solicitud.
- Los plugins de Flow Launcher son código de terceros que se ejecuta en tu dispositivo y puede leer archivos o usar la red según su propio comportamiento. No están cubiertos por esta política. Puedes desinstalar un plugin con `flow uninstall` y desactivar el puente o plugins concretos. Los plugins y entornos descargados permanecen en `FlowData` hasta que los elimines.

### 3.5 LocalSend (solo red local)

- LocalSend está desactivado por defecto. Cuando se activa, Lertaro se anuncia y escucha en la red local: multicast UDP en `224.0.0.167` y `ff12::fd3a:e420`, y un receptor HTTP/HTTPS en el puerto TCP 53317 (con reserva a puertos cercanos o dinámicos si está ocupado). Si el descubrimiento UDP está bloqueado, puede sondear direcciones de la subred local mediante HTTP para encontrar dispositivos.
- Otros dispositivos de la misma red local pueden ver el alias de tu dispositivo, su huella, dirección IP, puerto y protocolo, y pueden recibir los archivos o el texto que envíes. HTTPS está activado por defecto con un certificado autofirmado; un PIN de recepción opcional puede exigir aprobación antes de aceptar transferencias entrantes. LocalSend no usa internet ni servidores de Lertaro.

### 3.6 Enlaces, programas externos y plugins de terceros

- Abrir resultados de búsqueda, URL de favoritos, enlaces de sitios web, versiones o donaciones, comandos y acciones personalizados, el puente de QuickLook, integraciones de gestores de archivos o el navegador predeterminado entrega la URL, la ruta o el contenido correspondiente a un programa o sitio externo que hayas elegido. Se aplican sus prácticas de privacidad.
- Los plugins nativos incluidos forman parte de Lertaro y están cubiertos por esta política. Los plugins de la comunidad de Flow Launcher y los archivos de plugins que añadas manualmente son software de terceros y no están cubiertos por esta política.

## 4. Herramienta de diagnóstico (`get_dump_full`)

La herramienta `get_dump_full` es una utilidad independiente con licencia MIT distribuida desde <https://github.com/Lertaro/get_dmp_full>. No es necesaria para usar Lertaro y nunca se inicia automáticamente. Tú mismo descargas y ejecutas `get_dump_full.exe`, apruebas el aviso de administrador de Windows (necesario para leer los registros del servicio y capturar la memoria de los procesos) y confirmas el aviso en pantalla antes de que lea o escriba nada.

### 4.1 Qué recopila

La herramienta crea un paquete ZIP en tu directorio de trabajo actual (por defecto `<marca_de_tiempo>-<pid>.zip` junto al ejecutable, o la ruta que indiques con `--zip`) y deja una copia sin comprimir en `%TEMP%\get_dump_full\<marca_de_tiempo>-<pid>\`. Según tus respuestas, el paquete puede contener:

- **Registros y registros de clasificación de Lertaro:** `app.log`, `hook.log`, `service.log` y registros de diagnóstico de clasificación de búsqueda cuando existan (por ejemplo, `ranking-events*.jsonl`).
- **Detalles del sistema, hardware y software:** la salida de la herramienta integrada `fastfetch`, que puede incluir tu nombre de usuario de Windows, nombre del equipo, compilación del sistema operativo, hardware, configuración regional, paquetes instalados y entornos de ejecución.
- **Detalles de cuenta y permisos:** información de usuario, grupos y privilegios de `whoami`, valores de la directiva UAC del registro, listados de permisos de `icacls` para los directorios de instalación y de datos de Lertaro (que pueden incluir nombres de cuenta, SID y rutas) y versiones instaladas de .NET Framework, .NET Runtime y SDK.
- **Evidencias de fallos (salvo que elijas el modo de clasificación o `--no-dump`):** entradas de los registros de eventos Application y System relacionadas con Lertaro de las últimas 24 horas, archivos y colas de informes de errores de Windows para los ejecutables de Lertaro (como `Report.wer`, que puede contener rutas, nombres de usuario y seguimientos de pila), volcados de fallos existentes de Lertaro y un nuevo volcado de memoria con ProcDump de los procesos de Lertaro en ejecución. Por defecto se captura un minivolcado; un volcado completo de memoria solo se captura cuando lo eliges y confirmas el aviso. Los volcados de memoria pueden contener texto privado, contenido de documentos, datos de búsqueda, contenido del portapapeles, rutas de archivos y tokens de inicio de sesión.
- **Archivos de configuración solo si eliges Sí en el aviso de configuración (por defecto No):** `user-settings.json`, `plugin-settings.json`, `machine-settings.json` y sus copias de seguridad, rotaciones y versiones antiguas, para la copia instalada y para cada copia portable en ejecución (incluidas las carpetas de cada cuenta en `Data\Users`). Estos archivos pueden contener rutas de carpetas, favoritos, espacios de trabajo, reglas de búsqueda, configuración de plugins, un PIN de recepción de LocalSend y tokens de actualización cifrados.
- **Registros de recopilación:** `manifest.json` enumera los archivos del paquete y `run.log` registra errores de recopilación y puede contener rutas.

Aparte de los registros y los volcados de memoria, el recopilador no copia las cachés del índice de nombres de archivo de Lertaro, la base de datos de búsqueda de contenido, los archivos de historial ni las bases de datos de marcadores e historial de los navegadores.

> [!WARNING]
> Aunque rechaces incluir la configuración, los registros y los informes del sistema pueden revelar tu nombre de usuario de Windows y rutas de archivos, y los volcados de memoria pueden contener texto y tokens sensibles. Trata cada paquete de diagnóstico como información sensible, revisa `manifest.json` y compártelo solo con alguien de confianza.

### 4.2 Compartición y transferencia

- La herramienta nunca sube nada ni se conecta a internet por sí sola. Tras crear el ZIP, abre la carpeta que lo contiene y pregunta si quieres abrir el sitio de transferencia `https://app.dashbeam.net` en tu navegador predeterminado.
- Si eliges Sí, debes arrastrar manualmente el ZIP al sitio y enviar al desarrollador el ticket de transferencia de un solo uso que muestra la página. Dashbeam es un servicio de terceros con sus propios términos y política de privacidad. El desarrollador solo recibe el paquete y el ticket que decidas enviar.
- El ZIP permanece en tu equipo, y la copia sin comprimir en `%TEMP%\get_dump_full`, hasta que los elimines. Puedes cancelar en cualquier aviso, elegir No para la configuración, elegir el modo de clasificación o `--no-dump` para omitir los volcados de memoria y borrar ambos resultados cuando ya no los necesites.

## 5. Conservación y eliminación

Lertaro no almacena tus datos en ningún servidor que operemos, por lo que la conservación se controla por completo en tu dispositivo.

- **Instantáneas y cachés del índice:** se conservan hasta que quitas la unidad, el recurso compartido o la carpeta (quitarlos elimina su caché), reconstruyes el índice o eliminas el directorio de datos. Las instantáneas de unidades locales se reescriben a medida que cambia el índice.
- **Índice de contenido:** se actualiza a medida que los archivos supervisados cambian o desaparecen; las entradas ausentes se eliminan tras varias exploraciones sin encontrarlas. Permanece hasta que usas **Borrar índice** o **Reconstruir índice**, desactivas y borras los datos del plugin, o eliminas el directorio de datos.
- **Historial, favoritos, espacios de trabajo, configuración y registros:** se conservan hasta que los eliminas o borras, hasta que la rotación reemplaza las copias antiguas o hasta que borras los archivos. Los registros se truncan al alcanzar aproximadamente 1 MiB o al reiniciarse el proceso. Los archivos recibidos por LocalSend, los detalles de clasificación exportados, los ZIP de configuración exportados y los plugins o entornos de Flow permanecen hasta que los elimines.
- **Paquetes de diagnóstico:** el ZIP y la copia de `%TEMP%\get_dump_full` permanecen hasta que los elimines.
- **Desinstalación:** elimina el programa, el servicio, la entrada de inicio, el registro de URI y la entrada de PATH, pero deja `%LocalAppData%\Lertaro`, `%ProgramData%\Lertaro` (o la carpeta `Data` portable). Borra esas carpetas manualmente y elimina también `%TEMP%\LertaroUpdate-*`, `%TEMP%\get_dump_full` y los archivos exportados que ya no necesites.

## 6. Seguridad

- Los datos locales están protegidos por tu cuenta de Windows y los permisos NTFS. El servicio de indexación se ejecuta como `LocalSystem`, la aplicación de escritorio como usuario estándar y el auxiliar de enlace también como usuario estándar por defecto. El enlace elevado opcional está desactivado por defecto.
- El directorio de datos rechaza los vínculos por debajo de su raíz y rechaza el traslado a un volumen no local o extraíble. Los paquetes de actualización se verifican con una clave pública ECDSA P-256 integrada tanto en la aplicación como en el servicio elevado antes de extraerlos, y el directorio de preparación usa un nombre aleatorio por ejecución.
- LocalSend usa TLS con un certificado autofirmado por defecto, admite un PIN de recepción opcional y puede verificar sumas de comprobación SHA-256. Los tokens de actualización se cifran con una clave integrada en la aplicación en lugar de un almacén de credenciales de Windows.
- Ningún método de almacenamiento o transmisión es completamente seguro. Protege tu cuenta de Windows y tu directorio de datos, y revisa cualquier paquete de diagnóstico o exportación de clasificación antes de compartirlo.

## 7. Tus controles

- **Indexación:** activa o desactiva unidades en **Configuración → Índice → Unidades locales**, quita unidades de red, distribuciones WSL o carpetas para eliminar sus cachés, reconstruye un índice y edita las reglas de exclusión.
- **Búsqueda de contenido:** deja las carpetas supervisadas vacías para no indexar contenido, cambia las extensiones, los límites de tamaño y las exclusiones, o usa **Borrar índice** / **Reconstruir índice** en la configuración del plugin.
- **Historial:** usa los interruptores de **Configuración → Historial** y **Configuración → General**, elimina entradas individuales, borra las que tengan como máximo N usos o bórralas todas. El historial de carpetas de diálogo tiene su propio interruptor.
- **Favoritos, espacios de trabajo, inicio rápido y recordatorios:** edítalos, elimínalos o bórralos en sus páginas de configuración o en el propio panel.
- **Registros y exportaciones:** ve, filtra y borra registros en **Configuración → Estado del servicio**, baja el nivel de registro y elimina los archivos exportados de clasificación o configuración.
- **Funciones de red:** desactiva la comprobación de actualizaciones o las actualizaciones silenciosas, desactiva los plugins de Búsqueda web, Traductor, Puente de Flow Launcher, Marcadores e historial del navegador o LocalSend, edita los motores de búsqueda y los activadores, y rechaza el aviso del sitio de transferencia en la herramienta de diagnóstico.
- **Eliminación local completa:** cierra Lertaro, desinstálalo (ejecuta `portable-cleanup.bat` primero en la edición portable) y luego borra las carpetas de datos y los artefactos temporales indicados en la sección 5.

## 8. Cambios en esta política

Podemos actualizar esta política cuando cambien las funciones o las prácticas de datos. La versión actualizada se publicará en esta URL con una nueva fecha de «Última actualización». Como Lertaro es de código abierto, el historial de la documentación también es visible en el repositorio.

## 9. Contacto

Para preguntas sobre esta política o las prácticas de datos del producto, abre una incidencia en <https://github.com/Lertaro/Lertaro/issues> (o en <https://github.com/Lertaro/get_dmp_full/issues> para la herramienta de diagnóstico). No publiques datos personales, tokens ni paquetes de diagnóstico en una incidencia pública.
