# Apariencia y temas

Lertaro admite cambio de modo de tema y varias paletas de color. La página de Apariencia se encuentra en la parte inferior de la barra lateral izquierda (justo encima de "Acerca de").

## 1. Modos de tema

En la parte superior se presentan tres tarjetas de selección:

- **Modo Claro**: Mantiene la interfaz en claro; la cuadrícula inferior muestra únicamente los temas claros.
- **Modo Oscuro**: Mantiene la interfaz en oscuro; la cuadrícula inferior muestra únicamente los temas oscuros.
- **Seguir al sistema**: Alterna automáticamente entre dos temas seleccionados según el modo claro u oscuro de Windows. En este modo, la cuadrícula se divide en **Tema claro** y **Tema oscuro**, permitiéndote elegir esquemas distintos para el día y la noche sin reiniciar la aplicación.

> [!NOTE]
> Lertaro recuerda de forma independiente tus temas elegidos para el estilo claro y oscuro, preservando tu selección al alternar modos.

## 2. Tarjetas de selección de tema

Los temas se presentan en una cuadrícula interactiva. Cada tarjeta renderiza una miniatura fiel con la barra de búsqueda, sombras, jerarquía tipográfica y fila resaltada. El tema activo incluye un distintivo de verificación.

La lupa de cada vista previa usa el color de énfasis de ese tema. Al aplicarlo, cambian también los iconos de las ventanas de Lertaro en la barra de tareas y en `Alt+Tab`. Los complementos conservan sus iconos personalizados.

### Temas integrados y paquetes incluidos

- **Temas centrales integrados (CoreExtensions)**:
  - **Claro (Light)** / **Oscuro (Dark)**: Diseños minimalistas y limpios integrados con la estética nativa de Windows.
  - **Azul nórdico (Nordic Blue)**: Estilo elegante en tonos fríos con detalles azul hielo sobre fondo azul marino.
  - **Rosa sakura (Sakura Pink)**: Paleta suave y fresca en tonos pastel blanco y rosa.
  - **Ciberpunk (Cyberpunk)**: Alto contraste entre amarillo neón y púrpura medianoche.
- **Temas Anime (AnimeThemes, incluidos)**:
  - **Evangelion**, **Sakura Blossom** y **Weathering with You**.
- **Parejas de temas seleccionados (Curated Themes, incluidos)**:
  - 20 combinaciones emparejadas claro/oscuro: **Glaciar**, **Terracota**, **Bosque**, **Amatista**, **Carmesí**, **Grafito**, **Índigo**, **Menta**, **Champán**, **Ámbar**, **Rosé**, **Azul cerceta**, **Matcha**, **Moca**, **Obsidiana**, **Coral atardecer**, **Lavanda**, **Verde salvia**, **Pergamino** y **Azul cobalto**.

### Extensibilidad de temas mediante plugins

Todos los temas cumplen las especificaciones estándar de `Lertaro.PluginSdk`. Los desarrolladores pueden crear y distribuir plugins de temas propios para añadir nuevas paletas a esta cuadrícula.

## 3. Tamaño de fuente

En «Tamaño de fuente» puedes elegir entre **Normal** y **Grande**; el valor predeterminado es **Normal**. Al elegir **Grande**, todo el texto de la interfaz se amplía al instante, incluidos los resultados de búsqueda, las páginas de ajustes, los menús, las notificaciones y las ventanas de plugins, y las ventanas ya abiertas se actualizan en tiempo real. Esta opción es independiente de la cadena de respaldo de fuentes y no requiere reiniciar la aplicación.

## 4. Cadena de respaldo de fuentes de interfaz

Debajo de la cuadrícula de temas puedes configurar una lista ordenada de familias tipográficas para la interfaz. Cada fuente cubre los glifos que falten en la anterior y el respaldo predeterminado Segoe UI / Global User Interface permanece al final. Déjala vacía para usar las fuentes predeterminadas del sistema.
