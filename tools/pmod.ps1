# Asks PMod itself which games and cheats it has, without a game running: powershell -File tools/pmod.ps1 PATH\TO\PMod.exe build\pmod.json
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$a = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$all = $a.GetType('Pmod.Trainers').GetField('All').GetValue($null)
$rows = foreach ($t in $all) {
    $c = $t.Preview()
    [pscustomobject]@{ cls = $t.GetType().Name; game = $t.Game; exe = $t.Exes[0]; tested = ($t.TestedVersions -join ', '); cheats = $c.Count; signatures = $t.Sigs.Count }
}
[IO.File]::WriteAllText([IO.Path]::GetFullPath((Join-Path (Get-Location) $Out)), ($rows | ConvertTo-Json -Depth 3))
"$(@($rows).Count) games, $(($rows | Measure-Object cheats -Sum).Sum) cheats"
