using System.Runtime.InteropServices;

// Every library that is called by name belongs to Windows. A file of the same name beside Ledge.exe is not loaded.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
