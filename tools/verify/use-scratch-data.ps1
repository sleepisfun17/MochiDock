# Sends MochiDock's data folders (settings, log, caches) to a scratch folder, so a harness never reads or writes the real
# %AppData%\MochiDock or %LocalAppData%\MochiDock. Call it right after loading MochiDock.dll, before anything else touches the app.
param([Parameter(Mandatory)][Reflection.Assembly]$Assembly)
$paths = $Assembly.GetType('MochiDock.Services.AppDataPaths', $true)
$redirect = $paths.GetMethod('RedirectForTests', [Reflection.BindingFlags]'NonPublic,Static')
[string]$root = Join-Path ([IO.Path]::GetTempPath()) 'MochiDock.Verify'
$null = $redirect.Invoke($null, [object[]]@($root))
