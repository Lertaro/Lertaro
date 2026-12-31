# Appearance & Themes

Lertaro supports theme mode switching and multiple color palettes. The Appearance settings page is docked near the bottom of the left sidebar (just above "About").

## 1. Theme Modes

Three mode selection cards are displayed at the top of the page:

- **Light Mode**: Keeps the interface light; the theme selector grid displays only light-themed cards.
- **Dark Mode**: Keeps the interface dark; the grid displays only dark-themed cards.
- **Follow System**: Automatically switches between two user-specified themes as Windows toggles between light and dark modes. In this mode, the grid splits into **Light Theme** and **Dark Theme** selectors, allowing you to choose distinct palettes for day and night without requiring application restarts.

> [!NOTE]
> Lertaro independently remembers your chosen theme for both light and dark styles, preserving your selections when toggling modes.

## 2. Theme Selection Cards

Themes are presented in an interactive card grid. Each card renders an accurate mini preview of the search bar, shadow borders, typography hierarchy, and highlighted result row colors. The active theme is marked with a checkmark badge.

Each preview uses its own accent color for the magnifying glass. Applying a theme also updates the Lertaro window icons in the taskbar and `Alt+Tab`. Plugins keep their custom icons.

### Built-in & Bundled Themes

- **Core Built-in Themes (CoreExtensions)**:
  - **Light** / **Dark**: Clean and minimalistic designs that integrate with native Windows styling.
  - **Nordic Blue**: Cool-toned geek aesthetic featuring soft ice-blue accents against a deep navy backdrop.
  - **Sakura Pink**: Gentle, refreshing pastel rose and white palette.
  - **Cyberpunk**: High-contrast neon yellow and midnight purple.
- **Anime Themes (AnimeThemes, Bundled)**:
  - **Evangelion**, **Sakura Blossom**, and **Weathering with You**.
- **Curated Theme Pairs (Curated Themes, Bundled)**:
  - 20 paired light/dark palettes: **Glacier**, **Terracotta**, **Forest**, **Amethyst**, **Crimson**, **Graphite**, **Indigo**, **Mint**, **Champagne**, **Amber**, **Rosé**, **Ocean Teal**, **Matcha**, **Mocha**, **Obsidian**, **Coral Sunset**, **Lavender**, **Nordic Sage**, **Parchment Sepia**, and **Cobalt Blue**.

### Plugin Theme Extensibility

All themes adhere to the standard UI theme specifications provided by `Lertaro.PluginSdk`. Third-party developers can create and distribute custom theme plugins to register new palettes in this grid.

## 3. Font Size

Under "Font Size", choose between **Normal** and **Large**; the default is **Normal**. Choosing **Large** immediately enlarges all text across the interface, including search results, settings pages, menus, notifications, and plugin windows, and already-open windows update live. This setting is independent of the UI font fallback chain and requires no restart.

## 4. UI Font Fallback Chain

Configure an ordered list of UI font families below the theme grid. Each font covers glyphs the preceding family lacks, and Lertaro's built-in Segoe UI / Global User Interface fallback remains at the end. Leave the list empty to use the default system UI fonts.
