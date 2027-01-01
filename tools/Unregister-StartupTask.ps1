param([string]$TaskName = 'Side.Taskbar')
$ErrorActionPreference = 'Stop'
$task = Get-ScheduledTask -TaskName $TaskName -TaskPath '\' -ErrorAction SilentlyContinue
if (-not $task) { Write-Output 'Task not found.'; exit 0 }
if ($task.Description -notlike 'Side Taskbar:*') { throw 'The task is not identified as a Side Taskbar task.' }
Unregister-ScheduledTask -TaskName $TaskName -TaskPath '\' -Confirm:$false
Write-Output 'Side Taskbar scheduled task removed. Running windows and settings were not changed.'
