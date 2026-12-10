[简体中文](README.md) | English

# Reimu's NetSeal

Reimu's NetSeal is a Windows desktop application for automatic network dial-up connections.

Reimu's NetSeal is an experimental project, and is currently still in the development phase.

## Core Features of Reimu's NetSeal

* **Connect Before Login**: Built on a Windows Service architecture, it can establish network dial-up connections at boot time (before the user logs in).
* **Targeted Network Recognition**: Identifies and matches network environments, only initiating a dial-up connection when connected to the specified network.
* **Advanced Connection Management**: Supports automatic reconnection upon waking from sleep or modern standby, and reconnects automatically if the connection unexpectedly drops.

## Tech Stack of Reimu's NetSeal

* **Windows App SDK (WinUI 3)**: A modern Windows desktop application framework based on Fluent UI. In this project, NetSeal.WinUI uses Windows SDK self-contained to support running in unpackaged mode and uses Native AOT compilation to support running without the .NET runtime.
* **Windows Service**: Enables auto-start at boot and persistent background operation. In this project, NetSeal.Service uses Native AOT compilation to support running without the .NET Runtime.
* **Windows API / COM Interop**: Used for network state recognition and dial-up connection management. In this project, NetSeal.Core uses CsWin32 P/Invoke source generator to call the Windows API.
* **C#**: The project is written in C#. Its framework version is .NET 10.

## Comparing to the Task Scheduler, what advantages does Reimu's NetSeal have?

* **Friendly user interface.** The app is ready to use right after installation; advanced connection operations can be managed from a convenient UI window, with no need to set up a cumbersome Task Scheduler.
* **Highly controlable.** The application has the ability to control later connect behavior depends on the dial result.
* **Reconnect on disconnecting.** If the connection unexpectedly disconnected, the application will automatically reconnect.
* **Support modern standby on modern device.** To learn mored about modern standby, please check on the project document.

## Platform Availability

The application can only run on Windows 10 (version 1809 and later) or higher.

## Additional Information

Reimu's NetSeal project is completely written with Vibe-Coding.

## See Also

* Ancient Legacy -> [Ras.h header - Win32 apps | Microsoft Learn](https://learn.microsoft.com/windows/win32/api/ras/)
* WinUI 3 -> [WinUI 3 - Windows apps | Microsoft Learn](https://learn.microsoft.com/windows/apps/winui/winui3/)
* Modern Standby in Windows -> [Networking power management for Modern Standby platforms | Microsoft Learn](https://learn.microsoft.com/windows-hardware/design/device-experiences/networking-power-management-for-modern-standby-platforms)