# unity_recent_projects.ps1 - takes a drill's temporary project out of Unity's recent projects again (2027-01-01).
#
# Every start of the editor puts its project at the head of the list Unity Hub shows: 21 values in the registry. On a full list
# that pushes the last entry off, and a drill that keeps its folder (a failed one) keeps its place too. Unity itself drops an
# entry whose folder is gone, at a later start; it does not bring back what was pushed off. A drill that runs at every push
# calls this before and after the editor:
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File unity_recent_projects.ps1 -Before <file>
#   powershell -NoProfile -ExecutionPolicy Bypass -File unity_recent_projects.ps1 -Before <file> -Remove <project>
#
# The first notes the list. The second takes out that one project, closes the gap and, when the list was full, puts a noted
# entry that is no longer there back at the end, the most recent one first. Nothing else is judged: another editor can
# change the list meanwhile, and the list is read again right before it is written.
param([Parameter(Mandatory = $true)][string]$Before, [string]$Remove, [string]$Key = "HKCU:\Software\Unity Technologies\Unity Editor 5.x")
$ErrorActionPreference = "Stop"
$places = 21

function Read-Recent {
  $list = @()
  if (Test-Path -LiteralPath $Key) {
    $registry = Get-Item -LiteralPath $Key
    foreach ($name in $registry.GetValueNames()) {
      if ($name -match "^RecentlyUsedProjectPaths-([0-9]+)_h[0-9]+$" -and $registry.GetValueKind($name) -eq "Binary") {
        $list += [pscustomobject]@{ Place = [int]$Matches[1]; Name = $name; Value = [Convert]::ToBase64String($registry.GetValue($name)) }
      }
    }
  }
  return ,@($list | Sort-Object Place)
}
function Get-Plain([string]$value) { return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($value)).TrimEnd([char]0).Replace("\", "/").TrimEnd("/") }
function Get-State($list) { return ($list | ForEach-Object { $_.Name + "=" + $_.Value }) -join "`n" }

if (!$PSBoundParameters.ContainsKey("Remove")) {
  [IO.File]::WriteAllLines($Before, [string[]]@(Read-Recent | ForEach-Object { $_ } | ForEach-Object { $_.Value }))
  exit 0
}
$project = $Remove.Replace("\", "/").TrimEnd("/")
if (!$project) { Write-Output "NOTE - unity_recent_projects.ps1 was given no project to take out of Unity's recent projects"; exit 1 }

for ($attempt = 0; $attempt -lt 5; $attempt++) {
  $now = Read-Recent
  $keep = @($now | Where-Object { (Get-Plain $_.Value) -ne $project } | ForEach-Object { $_.Value })
  if ($keep.Count -eq $now.Count) { Write-Output "NOTE - $project was not among Unity's recent projects (the editor did not start, or it is stored under another spelling)"; exit 0 }
  if ($now.Count -ge $places -and (Test-Path -LiteralPath $Before)) {
    $there = @($keep | ForEach-Object { Get-Plain $_ })
    foreach ($value in [IO.File]::ReadAllLines($Before)) {
      if ($keep.Count -ge $places) { break }
      if ($value -and $there -notcontains (Get-Plain $value)) { $keep += $value }
    }
  }
  if ((Get-State (Read-Recent)) -cne (Get-State $now)) { continue }
  for ($i = 0; $i -lt $keep.Count; $i++) {
    if ($keep[$i] -cne $now[$i].Value) { Set-ItemProperty -LiteralPath $Key -Name $now[$i].Name -Value ([Convert]::FromBase64String($keep[$i])) -Type Binary }
  }
  for ($i = $keep.Count; $i -lt $now.Count; $i++) { Remove-ItemProperty -LiteralPath $Key -Name $now[$i].Name }
  exit 0
}
Write-Output "NOTE - Unity's recent projects kept changing; $project was left in them"
exit 1
