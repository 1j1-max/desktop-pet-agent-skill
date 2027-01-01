[CmdletBinding()]
param(
    [Parameter(Position=0)][string]$Model,
    [string]$Output,
    [string]$Blender,
    [ValidateSet('front','left','right','back')][string]$Front='front',
    [string]$TextureDir,
    [string]$Head='auto',
    [int]$Pose,
    [switch]$Interactive
)
$ErrorActionPreference='Stop'
function Find-PetBlender {
    param([string]$Executable)
    if ($Executable) {
        if (-not (Test-Path -LiteralPath $Executable -PathType Leaf)) { throw 'Blender executable not found.' }
        return (Resolve-Path -LiteralPath $Executable).Path
    }
    $app=Get-Command blender.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($app) { return $app.Source }
    $uninstall=@('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*')
    $installs=Get-ItemProperty -Path $uninstall -ErrorAction SilentlyContinue |
        Where-Object { $_.DisplayName -like 'Blender*' -and $_.InstallLocation } |
        Sort-Object -Property DisplayVersion -Descending
    foreach ($entry in $installs) {
        $file=Join-Path -Path $entry.InstallLocation -ChildPath 'blender.exe'
        if (Test-Path -LiteralPath $file -PathType Leaf) { return $file }
    }
    foreach ($root in @($env:ProgramFiles,$env:LOCALAPPDATA)) {
        if (-not $root) {continue}
        $found=Get-ChildItem -Path "$root\Blender Foundation\Blender *\blender.exe","$root\Programs\Blender Foundation\Blender *\blender.exe" -File -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending | Select-Object -First 1
        if ($found) {return $found.FullName}
    }
    throw 'Blender not found. Install Blender or pass -Blender with your blender.exe path.'
}

if (-not $Model -and $Interactive) {
    Add-Type -AssemblyName System.Windows.Forms
    $pick=New-Object System.Windows.Forms.OpenFileDialog
    $pick.Title='Desktop Pet Agent - choose one trusted FBX'
    $pick.Filter='FBX model (*.fbx)|*.fbx'
    if ($pick.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {exit 0}
    $Model=$pick.FileName
    $pick.Dispose()
}
if (-not $Model -or -not (Test-Path -LiteralPath $Model -PathType Leaf)) {throw 'Provide a local binary FBX file.'}
$path=(Resolve-Path -LiteralPath $Model).Path
if ([System.IO.Path]::GetExtension($path) -ine '.fbx') {throw 'Input must be an FBX file.'}
$program=Find-PetBlender -Executable $Blender
$py=Join-Path -Path $PSScriptRoot -ChildPath 'build.py'
$arguments=@('--background','--factory-startup','--disable-autoexec','--python-exit-code','1','--python',$py,'--',$path,'--front',$Front,'--head',$Head)
if ($Output) {$arguments+=@('--out',$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output))}
if ($TextureDir) {$arguments+=@('--texture-dir',(Resolve-Path -LiteralPath $TextureDir).Path)}
if ($PSBoundParameters.ContainsKey('Pose')) {$arguments+=@('--pose',[string]$Pose)}
if ($Interactive -and $env:PET_BUILD_NO_OPEN -ne '1') {$arguments+='--open-folder'}
& $program @arguments
if ($LASTEXITCODE -ne 0) {throw "Blender or local validation failed. Exit code $LASTEXITCODE."}
