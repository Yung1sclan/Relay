# Relay

Use a phone browser to control media and send text to a Windows PC over private Wi-Fi.

## Build and run

Use Windows 10 (2004 or newer) or Windows 11, the .NET 8 SDK and PowerShell 7. Run `./build.ps1` from the repository root.

To launch companion apps, build their repositories alongside this one using the folder names in the [app directory](https://github.com/Yung1sclan/Apps). You can also place their output folders together under Apps.

Open `Apps\Relay\Relay.exe`. Keep the files in its folder together. To add desktop and Start menu shortcuts run `./install.ps1`. Run `./install.ps1 -Remove` before moving the folder.

## Using Relay

Use only on trusted private Wi-Fi. Select your home network, click Start Relay and scan the QR code or open the displayed address on your phone. If Windows prompts for firewall access, allow private networks only. Type the six-digit PIN within five minutes and approve your phone's address on the PC. Keep the phone tab open. It can send media and volume commands, open listed utilities and send text to the PC inbox. Copying received text requires a click on the PC.

Relay uses unencrypted HTTP on port 47259. Avoid sensitive text and never forward this port. Stop Relay or close the window to disconnect. Pairing and control are limited to the selected subnet. Paired sessions expire after 20 idle minutes.

## Testing

Run `./test.ps1` after building. Generated test files stay under Tests.

[All apps](https://github.com/Yung1sclan/Apps) · [HK Grotesk license](HKGrotesk-OFL.txt) · [Inter license](Inter-LICENSE.txt)
