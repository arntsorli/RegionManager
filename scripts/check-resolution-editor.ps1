# Exercise draft operations and persistence without showing a window or sending input.
param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/local-test'))
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this check with pwsh -STA.' }
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.Core.dll')
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.App.dll')
$assembly = [AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq 'RegionManager.App' })[0]
$type = $assembly.GetType('RegionManager.App.ResolutionEditor')
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$path = Join-Path ([IO.Path]::GetTempPath()) ('region-resolution-editor-' + [guid]::NewGuid().ToString('N') + '.json')
try {
    $editor = $type.GetConstructors()[0].Invoke(@())
    $save = [Action[RegionManager.Core.ResolutionLayout]] {
        param($layout)
        $layouts = [RegionManager.Core.ResolutionLayouts]::new()
        $layouts.Layouts.Add($layout)
        $layouts.Save($path)
    }.GetNewClosure()
    $editor.add_ApplyRequested($save)
    $editor.LoadResolution(3440, 1440, $null)
    $split = $type.GetMethod('Split', $flags)
    [void]$split.Invoke($editor, @([RegionManager.Core.SplitAxis]::Vertical))
    $draft = $type.GetField('draft', $flags).GetValue($editor)
    $editor.Measure([Windows.Size]::new(800, 500))
    $editor.Arrange([Windows.Rect]::new(0, 0, 800, 500))
    $editor.UpdateLayout()
    [void]$type.GetMethod('Draw', $flags).Invoke($editor, @())
    $handles = $type.GetField('handles', $flags).GetValue($editor)
    if ($handles.Count -ne 1) { throw 'The split handle was not rendered.' }
    $handle = $handles[0]; $parent = $handle.Item2
    $type.GetField('dragging', $flags).SetValue($editor, $handle)
    $point = [Windows.Point]::new($parent.X + $parent.Width * .73, $parent.Y + $parent.Height / 2)
    [void]$type.GetMethod('MoveDivider', $flags).Invoke($editor, @($point))
    if ([Math]::Abs($draft.Root.Ratio - .73) -gt .000001) { throw 'Moving the split did not update its ratio.' }
    $type.GetField('dragging', $flags).SetValue($editor, $null)
    $type.GetField('selectedRegion', $flags).SetValue($editor, $draft.Root.Second.Id)
    [void]$split.Invoke($editor, @([RegionManager.Core.SplitAxis]::Horizontal))
    if ($draft.Root.Regions().Count -ne 3 -or -not $editor.IsDirty) { throw 'Nested split did not update the draft.' }
    $handles = $type.GetField('handles', $flags).GetValue($editor)
    $nested = @($handles | Where-Object { $_.Item1.Id -eq $draft.Root.Second.Id })
    if ($nested.Count -ne 1) { throw 'The nested split handle was not rendered.' }
    $nestedHandle = $nested[0]; $parent = $nestedHandle.Item2
    $type.GetField('dragging', $flags).SetValue($editor, $nestedHandle)
    $point = [Windows.Point]::new($parent.X + $parent.Width / 2, $parent.Y + $parent.Height * .4)
    [void]$type.GetMethod('MoveDivider', $flags).Invoke($editor, @($point))
    if ([Math]::Abs($draft.Root.Second.Ratio - .4) -gt .000001) { throw 'Moving the nested split did not use its parent bounds.' }
    $type.GetField('dragging', $flags).SetValue($editor, $null)
    if (Test-Path -LiteralPath $path) { throw 'Draft was saved before applying.' }
    $type.GetField('selectedSplit', $flags).SetValue($editor, $draft.Root.Second.Id)
    [void]$type.GetMethod('RemoveSplit', $flags).Invoke($editor, @())
    if ($draft.Root.Regions().Count -ne 2) { throw 'Removing the selected split failed.' }
    [void]$type.GetMethod('Apply', $flags).Invoke($editor, @())
    if ($editor.IsDirty -or -not (Test-Path -LiteralPath $path)) { throw 'Applying did not save and clear the draft.' }
    $saved = [RegionManager.Core.ResolutionLayouts]::Load($path).Find(3440, 1440)
    if ($null -eq $saved -or $saved.Root.Regions().Count -ne 2 -or [Math]::Abs($saved.Root.Ratio - .73) -gt .000001) { throw 'Saved layout did not round-trip.' }
    'PASS: moving a split, nested split, removal and apply persisted the resolution layout.'
} finally {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}
