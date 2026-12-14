param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/local-test'))
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this check with pwsh -STA.' }
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.Core.dll')
Add-Type -Path (Join-Path $OutputDirectory 'RegionManager.App.dll')
$assembly = [AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq 'RegionManager.App' })[0]
$windowType = $assembly.GetType('RegionManager.App.MainWindow')
$managerType = $assembly.GetType('RegionManager.App.WindowManager')
$memoryType = $assembly.GetType('RegionManager.App.WindowMemory')
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$path = Join-Path ([IO.Path]::GetTempPath()) ('region-layouts-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($path)
$memory = $null
try {
    $window = $windowType.GetConstructors()[0].Invoke(@())
    $windowType.GetField('dataDirectory', $flags).SetValue($window, $path)
    # Supply the dashboard with an isolated manager without registering global hooks.
    $manager = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($managerType)
    $manager.Configuration = [RegionManager.Core.LayoutConfiguration]::new()
    $fallback = [RegionManager.Core.MonitorLayout]::new(); $fallback.Device = '*'
    $fallback.Regions.Add([RegionManager.Core.RelativeRegion]@{ X=0; Y=0; Width=1; Height=1 })
    $manager.Configuration.Monitors.Add($fallback)
    $manager.ResolutionLayouts = [RegionManager.Core.ResolutionLayouts]::new()
    $memoryCtor = $memoryType.GetConstructors() | Where-Object { $_.GetParameters().Count -eq 3 }
    $memory = $memoryCtor.Invoke(@([string]$path, [Func[bool]]{ $false }, [Action[string]]{ param($message) }))
    $managerType.GetField('<Memory>k__BackingField', $flags).SetValue($manager, $memory)
    $windowType.GetField('manager', $flags).SetValue($window, $manager)
    $name = $windowType.GetField('LayoutName', $flags).GetValue($window)
    $save = $windowType.GetMethod('SaveResolutionLayout', $flags)
    $first = [RegionManager.Core.ResolutionLayout]::new(); $first.Width=1920; $first.Height=1080
    [void]$first.Root.Split($first.Root.Id, [RegionManager.Core.SplitAxis]::Vertical)
    $name.Text='Arbeid'; [void]$save.Invoke($window, @($first))
    $second = [RegionManager.Core.ResolutionLayout]::new(); $second.Width=1920; $second.Height=1080
    [void]$second.Root.Split($second.Root.Id, [RegionManager.Core.SplitAxis]::Horizontal)
    $name.Text='Spill'; [void]$save.Invoke($window, @($second))
    $stored = [RegionManager.Core.ResolutionLayouts]::Load((Join-Path $path 'resolution-layouts.json'))
    if ($stored.Layouts.Count -ne 2 -or $stored.Find(1920,1080).Name -ne 'Spill') { throw 'Saving the second layout did not preserve and activate both layouts.' }
    $duplicateRejected = $false
    try { $name.Text='Arbeid'; [void]$save.Invoke($window, @($second)) } catch { $duplicateRejected = $true }
    $afterRejected = [RegionManager.Core.ResolutionLayouts]::Load((Join-Path $path 'resolution-layouts.json'))
    if (-not $duplicateRejected -or $afterRejected.Layouts.Count -ne 2 -or $afterRejected.Find(1920,1080).Name -ne 'Spill') { throw 'A duplicate name changed the saved layouts.' }
    $firstStored = $stored.Layouts | Where-Object Name -eq 'Arbeid'
    $name.Text='Arbeid'; [void]$save.Invoke($window, @([RegionManager.Core.ResolutionLayout]$firstStored))
    $stored = [RegionManager.Core.ResolutionLayouts]::Load((Join-Path $path 'resolution-layouts.json'))
    if ($stored.Layouts.Count -ne 2 -or $stored.Find(1920,1080).Name -ne 'Arbeid') { throw 'Switching the active layout lost an alternative.' }
    $secondStored = [RegionManager.Core.ResolutionLayout]($stored.Layouts | Where-Object Name -eq 'Spill')
    $firstStored = [RegionManager.Core.ResolutionLayout]($stored.Layouts | Where-Object Name -eq 'Arbeid')
    $windowType.GetField('editorResolution', $flags).SetValue($window, [ValueTuple[int,int]]::new(1920,1080))
    [void]$windowType.GetMethod('UpdateLayoutChoices', $flags).Invoke($window, @($secondStored.Id))
    [void]$windowType.GetMethod('LoadLayoutDraft', $flags).Invoke($window, @($secondStored))
    $choice = $windowType.GetField('LayoutChoice', $flags).GetValue($window)
    $firstItem = @($choice.Items | Where-Object { $_.Tag -eq $firstStored.Id })[0]
    $choice.SelectedItem = $firstItem
    if ($windowType.GetField('selectedLayoutId', $flags).GetValue($window) -ne $firstStored.Id -or $name.Text -ne 'Arbeid') { throw 'Selecting a saved layout did not load it.' }
    [void]$windowType.GetMethod('NewLayoutClicked', $flags).Invoke($window, @($null, [Windows.RoutedEventArgs]::new()))
    $editor = $windowType.GetField('resolutionEditor', $flags).GetValue($window)
    if (-not $editor.IsDirty -or $choice.SelectedItem -ne $null -or $name.Text -ne 'Oppsett 1') { throw 'New layout did not create a named draft.' }
    'PASS: dashboard saving preserved two alternatives and switched the active layout.'
} finally {
    if ($memory) { $memory.Dispose() }
    foreach ($name in @('resolution-layouts.json','resolution-layouts.json.tmp','window-regions.json','window-placements.json','diagnostics.log')) {
        $file = Join-Path $path $name
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}
