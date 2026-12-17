# LocalSend (Configuración)

Lertaro incluye un motor de transmisión inalámbrica local nativamente compatible con el protocolo de código abierto [LocalSend](https://localsend.org). Sin necesidad de internet ni cables, permite compartir archivos, carpetas y texto plano entre ordenadores Windows, Mac, Linux, iPhone, iPad y dispositivos Android en la misma red local. La página se encuentra en **Configuración → LocalSend**.

## 1. Configuración básica del servicio

- **Habilitar transmisión LocalSend**: Interruptor maestro. Al activarlo, Lertaro inicia un servicio de escucha en segundo plano y añade la opción "Enviar a otros dispositivos..." al menú de la bandeja del sistema.
- **Nombre de dispositivo**: El alias visible para otros dispositivos en la red local. Se genera a partir del nombre del equipo y puede cambiarse (p. ej., `Portátil de trabajo`).
- `Tiempo de espera de búsqueda (ms)` — Tiempo de espera de las respuestas de los dispositivos durante la búsqueda en la red local. Auméntalo si a veces no se detectan.
- **Puerto del servicio**: Puerto de escucha HTTP/HTTPS (por defecto `53317`, estándar de LocalSend). Modificable si entra en conflicto con otros servicios.

## 2. Seguridad, cifrado y almacenamiento

- **Transferencia cifrada (HTTPS)**: Activado por defecto. Utiliza TLS en las comunicaciones locales para evitar interceptaciones de paquetes.
- `Verificar durante el envío` — Crear sumas de comprobación SHA-256 al enviar archivos (puede retrasar el inicio de la transferencia).
- `Verificar después de recibir` — Verificar las sumas SHA-256 proporcionadas por el remitente después de recibir los archivos.
- **Código PIN de recepción**: PIN opcional (dejar vacío para desactivar). Si se configura, el emisor debe introducir el PIN coincidente antes de que se acepte la transferencia.
- **Guardar archivos automáticamente**: Acepta y guarda transferencias de dispositivos locales automáticamente sin requerir confirmación manual.
- **Directorio de guardado**: Carpeta de destino predeterminada para los archivos recibidos (por defecto la carpeta Descargas del sistema), personalizable mediante el botón Examinar.

## 3. Ventana de envío y flujo de trabajo

- **Invocación por atajo**: Dentro de la ventana de búsqueda rápida, pulsa el atajo predeterminado **`Ctrl+S`** (reasignable en [**Configuración → Atajos de teclado**](./hotkeys-page)) para abrir la ventana de envío de LocalSend.
- **Modos de envío**: Alterna entre los modos **[Enviar archivos / carpetas]** y **[Enviar texto]** en la parte superior.
- **Envío por arrastre**: Arrastra archivos directamente desde los resultados de Lertaro, el Panel rápido o el Explorador hacia la ventana. El radar detecta automáticamente los dispositivos en línea; pulsa sobre el destinatario para transferir los archivos.
- **Portapapeles** — En el modo de archivos, pulsa **[Añadir del portapapeles]** o Ctrl+V para pegar archivos, carpetas o imágenes. Lertaro lee los archivos originales y guarda las imágenes del portapapeles en memoria. Conserva el formato original cuando está disponible y codifica los mapas de bits como PNG sin crear archivos temporales.
