# Run with pwsh -STA after building Release. This checks the editor's persistence
# against a uniquely named temporary file; it does not simulate mouse input.
param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/RegionManager.App/bin/Release/net10.0-windows'))
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this check with pwsh -STA.' }
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.Core.dll')
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.App.dll')
$assembly = [AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq 'RegionManager.App' })[0]
$editorType = $assembly.GetType('RegionManager.App.AreaEditor')
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$path = Join-Path ([IO.Path]::GetTempPath()) ('region-manager-editor-' + [guid]::NewGuid().ToString('N') + '.json')
$apply = [Action[RegionManager.Core.AreaLayout]] { param($layout) }
try {
    $editor = $editorType.GetConstructors()[0].Invoke(@([string]$path, $apply))
    $name = $editorType.GetField('name', $flags).GetValue($editor)
    $name.Text = 'Edited preset'
    $editorType.GetMethod('UseLayout', $flags).Invoke($editor, @())
    if (Test-Path -LiteralPath $path) { throw 'Unsaved changes were activated.' }
    $editorType.GetMethod('SaveDraft', $flags).Invoke($editor, @())
    $editorType.GetMethod('UseLayout', $flags).Invoke($editor, @())
    if ([RegionManager.Core.AreaLayoutLibrary]::Load($path).SelectedName -ne 'Edited preset') { throw 'Selection was not saved.' }
    $list = $editorType.GetField('layouts', $flags).GetValue($editor)
    for ($i = 0; $i -lt 3; $i++) {
        $list.SelectedIndex = 0
        if ($null -eq $list.SelectedItem) { throw "Preset $i could not be selected." }
        $editorType.GetMethod('DeleteLayout', $flags).Invoke($editor, @())
    }
    $reopened = $editorType.GetConstructors()[0].Invoke(@([string]$path, $apply))
    $reopenedList = $editorType.GetField('layouts', $flags).GetValue($reopened)
    if ($reopenedList.Items.Count -ne 0 -or [RegionManager.Core.AreaLayoutLibrary]::Load($path).SelectedName) {
        throw 'Deleted presets reappeared or a deleted selection remained active.'
    }
    Write-Output 'PASS: unsaved edits, selection, and deletion of all presets.'
} finally {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}
