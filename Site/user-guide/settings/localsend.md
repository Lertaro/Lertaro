# LocalSend Settings

Lertaro includes a built-in transmission engine natively compatible with the open-source [LocalSend](https://localsend.org) protocol. Without requiring internet access or physical cables, you can share files, directories, and raw text across Windows PCs, Macs, Linux workstations, iPhones, iPads, and Android devices on the same local network. The settings page is located under **Settings → LocalSend**.

## 1. Basic & Network Settings

- **Enable LocalSend Transfer Service**: Master switch. When enabled, Lertaro starts a lightweight background listener and activates the "Send to other devices..." item in the tray context menu.
- **Device Name**: The alias broadcast to other devices across the local subnet. Automatically generated from your computer name by default, and fully customizable (e.g. `Work Laptop`).
- `Discovery Timeout (ms)` — How long to wait for devices to respond during a LAN scan. Increase this if devices appear intermittently.
- **Service Port**: The HTTP/HTTPS listener port (follows the official LocalSend standard default `53317`). Can be changed if conflicting with other local services.

## 2. Security, Encryption & Storage

- **Encrypted Transfer (HTTPS)**: Enabled by default. Uses TLS encryption for all cross-device transfers to prevent local packet inspection.
- `Verify While Sending` — Create SHA-256 checksums when sending files (may add a delay before transfer).
- `Verify After Receiving` — Verify sender-provided SHA-256 checksums after files are received.
- **Receive PIN Code**: Optional PIN (leave blank to disable). When configured, incoming senders must input this PIN before transfers are accepted.
- **Auto-Save Files**: When checked, incoming transfers from local devices are automatically accepted and written to disk without prompt dialogs.
- **Save Directory**: The destination folder where received files are saved (defaults to the system's Downloads folder), customizable via the browse button.

## 3. Sender Window & Workflows

- **Hotkey Activation**: Inside the Quick Search Window, press the default shortcut **`Ctrl+S`** (rebindable under [**Settings → Hotkeys**](./hotkeys-page)) to summon the standalone LocalSend sender window.
- **Mode Switching**: Toggle between **[Send Files / Folders]** and **[Send Text]** modes at the top of the sender window.
- **Drag-and-Drop Staging**: Drag files directly from Lertaro search results, Quick Panel workspaces, or File Explorer into the sender window. The radar discovers online devices on the LAN; click any target device card to start sending.
- **Clipboard** — In Files mode, click **[Add from Clipboard]** or press Ctrl+V to paste files, folders, or images. Lertaro reads files directly and keeps clipboard images in memory. It uses the original image format when available and encodes bitmap pixels as PNG without creating a temporary file.
