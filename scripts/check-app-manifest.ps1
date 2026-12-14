param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class RegionManagerManifestReader {
 [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
 [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
 [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
 [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
 [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr resource);
 [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr module, IntPtr resource);
 public static string Read(string file) {
  var module = LoadLibraryEx(file, IntPtr.Zero, 2);
  if (module == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
  try {
   var resource = FindResource(module, new IntPtr(1), new IntPtr(24));
   if (resource == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
   var bytes = new byte[SizeofResource(module, resource)];
   Marshal.Copy(LockResource(LoadResource(module, resource)), bytes, 0, bytes.Length);
   return Encoding.UTF8.GetString(bytes);
  } finally { FreeLibrary(module); }
 }
}
'@
$manifest = [RegionManagerManifestReader]::Read((Resolve-Path -LiteralPath $Executable).Path)
if ($manifest -notmatch 'PerMonitorV2' -or $manifest -notmatch 'true/pm') { throw 'Executable manifest is missing the expected DPI declarations.' }
'PASS: executable manifest includes both DPI declarations.'
