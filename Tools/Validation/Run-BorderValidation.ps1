param(
    [string]$UnityEditorPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe',
    [switch]$TargetArrivalExperiment,
    [switch]$FreshFoodScent,
    [switch]$FoodScentRecovery,
    [switch]$ReturnHomeExit,
    [switch]$AntAvoidance,
    [switch]$FoodTrail,
    [switch]$FoodTrailDetection,
    [switch]$FoodTrailFollowing,
    [switch]$ShortRangeVision,
    [ValidateSet("52", "53", "6")][string]$AdvancedNavigationPhase
)
$repositoryPath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$validationPath = Join-Path $repositoryPath 'Temp\BorderValidation'
$logPath = Join-Path $repositoryPath 'Temp\BorderValidation.log'
New-Item -ItemType Directory -Path "$validationPath\Assets\Editor", "$validationPath\Assets\Scripts", "$validationPath\ProjectSettings", "$validationPath\Packages" -Force | Out-Null
Copy-Item -Path "$repositoryPath\Assets\Scripts\*.cs" -Destination "$validationPath\Assets\Scripts"
Copy-Item -LiteralPath "$PSScriptRoot\BorderValidation.cs" -Destination "$validationPath\Assets\Editor\BorderValidation.cs"
Copy-Item -LiteralPath "$repositoryPath\ProjectSettings\ProjectVersion.txt" -Destination "$validationPath\ProjectSettings"
Copy-Item -LiteralPath "$repositoryPath\ProjectSettings\TagManager.asset" -Destination "$validationPath\ProjectSettings"
'{"dependencies":{"com.unity.modules.physics2d":"1.0.0","com.unity.modules.imgui":"1.0.0"}}' | Set-Content -LiteralPath "$validationPath\Packages\manifest.json"
$validationMethod = 'BorderValidation.Run'
if ($TargetArrivalExperiment) {
    Copy-Item -LiteralPath "$PSScriptRoot\TargetArrivalValidation.cs" -Destination "$validationPath\Assets\Editor\TargetArrivalValidation.cs"
    $validationMethod = 'TargetArrivalValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\TargetArrivalValidation.log'
}
if ($FreshFoodScent) {
    Copy-Item -LiteralPath "$PSScriptRoot\FreshFoodScentValidation.cs" -Destination "$validationPath\Assets\Editor\FreshFoodScentValidation.cs"
    $validationMethod = 'FreshFoodScentValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\FreshFoodScentValidation.log'
}
if ($FoodScentRecovery) {
    Copy-Item -LiteralPath "$PSScriptRoot\FoodScentRecoveryValidation.cs" -Destination "$validationPath\Assets\Editor\FoodScentRecoveryValidation.cs"
    $validationMethod = 'FoodScentRecoveryValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\FoodScentRecoveryValidation.log'
}
if ($ReturnHomeExit) {
    Copy-Item -LiteralPath "$PSScriptRoot\ReturnHomeExitValidation.cs" -Destination "$validationPath\Assets\Editor\ReturnHomeExitValidation.cs"
    $validationMethod = 'ReturnHomeExitValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\ReturnHomeExitValidation.log'
}
if ($AntAvoidance) {
    Copy-Item -LiteralPath "$PSScriptRoot\AntAvoidanceValidation.cs" -Destination "$validationPath\Assets\Editor\AntAvoidanceValidation.cs"
    $validationMethod = 'AntAvoidanceValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\AntAvoidanceValidation.log'
}
if ($FoodTrail) {
    Copy-Item -LiteralPath "$PSScriptRoot\FoodTrailValidation.cs" -Destination "$validationPath\Assets\Editor\FoodTrailValidation.cs"
    $validationMethod = 'FoodTrailValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\FoodTrailValidation.log'
}
if ($FoodTrailDetection) {
    Copy-Item -LiteralPath "$PSScriptRoot\FoodTrailDetectionValidation.cs" -Destination "$validationPath\Assets\Editor\FoodTrailDetectionValidation.cs"
    $validationMethod = 'FoodTrailDetectionValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\FoodTrailDetectionValidation.log'
}
if ($FoodTrailFollowing) {
    Copy-Item -LiteralPath "$PSScriptRoot\FoodTrailFollowingValidation.cs" -Destination "$validationPath\Assets\Editor\FoodTrailFollowingValidation.cs"
    $validationMethod = 'FoodTrailFollowingValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\FoodTrailFollowingValidation.log'
}
if ($ShortRangeVision) {
    Copy-Item -LiteralPath "$PSScriptRoot\ShortRangeVisionValidation.cs" -Destination "$validationPath\Assets\Editor\ShortRangeVisionValidation.cs"
    $validationMethod = 'ShortRangeVisionValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\ShortRangeVisionValidation.log'
}
if ($AdvancedNavigationPhase) {
    Copy-Item -LiteralPath "$PSScriptRoot\AdvancedNavigationValidation.cs" -Destination "$validationPath\Assets\Editor\AdvancedNavigationValidation.cs"
    $entry = @{ '52' = 'RunSensing'; '53' = 'RunCommitment'; '6' = 'RunTraffic' }[$AdvancedNavigationPhase]
    $validationMethod = 'AdvancedNavigationValidation.' + $entry
    $logPath = Join-Path $repositoryPath ('Temp\Phase' + $AdvancedNavigationPhase + 'Validation.log')
}
$validationArguments = @('-batchmode', '-nographics', '-projectPath', ('"' + $validationPath + '"'), '-executeMethod', $validationMethod, '-logFile', ('"' + $logPath + '"'))
$validationProcess = Start-Process -FilePath $UnityEditorPath -ArgumentList $validationArguments -WindowStyle Hidden -Wait -PassThru
Select-String -LiteralPath $logPath -Pattern 'BORDER CHECK PASS:', 'TARGET CHECK PASS:', 'FRESH SCENT CHECK PASS:', 'RECOVERY CHECK PASS:', 'HOME EXIT CHECK PASS:', 'ANT AVOIDANCE CHECK PASS:', 'FOOD TRAIL CHECK PASS:', 'TRAIL DETECTION CHECK PASS:', 'TRAIL FOLLOW CHECK PASS:', 'VISION CHECK PASS:', 'PHASE52 CHECK PASS:', 'PHASE53 CHECK PASS:', 'PHASE6 CHECK PASS:', 'Exception:', 'error CS' | ForEach-Object { $_.Line }
if ($validationProcess.ExitCode -ne 0) { throw "Unity validation failed; inspect $logPath" }
