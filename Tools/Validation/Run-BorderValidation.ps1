param(
    [string]$UnityEditorPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe',
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$ValidationWorkspace = 'BorderValidation',
    [switch]$TargetArrivalExperiment,
    [switch]$FreshFoodScent,
    [switch]$FoodScentRecovery,
    [switch]$ReturnHomeExit,
    [switch]$AntAvoidance,
    [switch]$RouteTraffic,
    [switch]$FoodTrail,
    [switch]$FoodTrailDetection,
    [switch]$FoodTrailFollowing,
    [switch]$ShortRangeVision,
    [switch]$ObstacleSensory,
    [switch]$NestApproach,
    [switch]$Portals,
    [switch]$WorldLayers,
    [switch]$RenderWorldLayers,
    [switch]$UndergroundTerrain,
    [switch]$RenderUndergroundTerrain,
    [switch]$WorldMembership,
    [switch]$AutonomousExcavation,
    [switch]$ExcavationTrafficBenchmark,
    [switch]$ExcavationTrafficBenchmarkWithStalls,
    [switch]$ExcavationReturn,
    [switch]$QueenAnt,
    [ValidateSet("52", "53", "6", "return")][string]$AdvancedNavigationPhase
)
$repositoryPath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$validationPath = Join-Path (Join-Path $repositoryPath 'Temp') $ValidationWorkspace
$logPath = Join-Path $repositoryPath 'Temp\BorderValidation.log'
New-Item -ItemType Directory -Path "$validationPath\Assets\Editor", "$validationPath\Assets\Scripts", "$validationPath\ProjectSettings", "$validationPath\Packages" -Force | Out-Null
Copy-Item -Path "$repositoryPath\Assets\Scripts\*.cs" -Destination "$validationPath\Assets\Scripts"
Copy-Item -Path "$repositoryPath\Assets\Scripts\*.cs.meta" -Destination "$validationPath\Assets\Scripts"
Copy-Item -LiteralPath "$PSScriptRoot\BorderValidation.cs" -Destination "$validationPath\Assets\Editor\BorderValidation.cs"
Copy-Item -LiteralPath "$repositoryPath\ProjectSettings\ProjectVersion.txt" -Destination "$validationPath\ProjectSettings"
Copy-Item -LiteralPath "$repositoryPath\ProjectSettings\TagManager.asset" -Destination "$validationPath\ProjectSettings"
Copy-Item -LiteralPath "$repositoryPath\ProjectSettings\ProjectSettings.asset" -Destination "$validationPath\ProjectSettings"
$validationDependencies = @{'com.unity.modules.physics2d'='1.0.0';'com.unity.modules.imgui'='1.0.0';'com.unity.modules.imageconversion'='1.0.0';'com.unity.modules.tilemap'='1.0.0'}
$projectPackages = Get-Content -LiteralPath "$repositoryPath\Packages\manifest.json" -Raw | ConvertFrom-Json
foreach ($packageName in @('com.unity.ugui','com.unity.inputsystem')) {
    $cachedPackage = Get-ChildItem -LiteralPath "$repositoryPath\Library\PackageCache" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name.StartsWith($packageName + '@') } | Select-Object -First 1
    $validationDependencies[$packageName] = if ($cachedPackage) { 'file:' + $cachedPackage.FullName.Replace('\','/') } else { $projectPackages.dependencies.$packageName }
}
@{dependencies=$validationDependencies} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$validationPath\Packages\manifest.json"
$validationMethod = 'BorderValidation.Run'
if ($RouteTraffic) {
    Copy-Item -LiteralPath "$PSScriptRoot\RouteTrafficValidation.cs" -Destination "$validationPath\Assets\Editor"
    $validationMethod = 'RouteTrafficValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\RouteTrafficValidation.log'
}
if ($Portals) {
    Copy-Item -LiteralPath "$PSScriptRoot\PortalValidation.cs" -Destination "$validationPath\Assets\Editor"
    $validationMethod = 'PortalValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\PortalValidation.log'
}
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
    $entry = @{ '52' = 'RunSensing'; '53' = 'RunCommitment'; '6' = 'RunTraffic'; 'return' = 'RunReturnTrail' }[$AdvancedNavigationPhase]
    $validationMethod = 'AdvancedNavigationValidation.' + $entry
    $logPath = Join-Path $repositoryPath ('Temp\Phase' + $AdvancedNavigationPhase + 'Validation.log')
}
if ($ObstacleSensory) {
    Copy-Item -LiteralPath "$PSScriptRoot\ObstacleSensoryValidation.cs" -Destination "$validationPath\Assets\Editor\ObstacleSensoryValidation.cs"
    $validationMethod = 'ObstacleSensoryValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\ObstacleSensorValidation.log'
}
if ($NestApproach) {
    Copy-Item -LiteralPath "$PSScriptRoot\NestApproachValidation.cs" -Destination "$validationPath\Assets\Editor\NestApproachValidation.cs"
    $validationMethod = 'NestApproachValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\NestApproachValidation.log'
}
if ($WorldLayers -or $RenderWorldLayers) {
    Copy-Item -LiteralPath "$PSScriptRoot\WorldLayerValidation.cs" -Destination "$validationPath\Assets\Editor\WorldLayerValidation.cs"
    Copy-Item -LiteralPath "$repositoryPath\Assets\Editor\WorldLayerSetup.cs" -Destination "$validationPath\Assets\Editor\WorldLayerSetup.cs"
    New-Item -ItemType Directory -Path "$validationPath\Assets\Scenes" -Force | Out-Null
    Copy-Item -LiteralPath "$repositoryPath\Assets\Scenes\SampleScene.unity", "$repositoryPath\Assets\Scenes\SampleScene.unity.meta" -Destination "$validationPath\Assets\Scenes"
    $validationMethod = if ($RenderWorldLayers) { 'WorldLayerValidation.Render' } else { 'WorldLayerValidation.Run' }
    $logPath = Join-Path $repositoryPath 'Temp\WorldLayerValidation.log'
}
if ($UndergroundTerrain -or $RenderUndergroundTerrain) {
    Copy-Item -LiteralPath "$PSScriptRoot\UndergroundTerrainValidation.cs" -Destination "$validationPath\Assets\Editor\UndergroundTerrainValidation.cs"
    Copy-Item -LiteralPath "$repositoryPath\Assets\Editor\UndergroundTerrainSetup.cs" -Destination "$validationPath\Assets\Editor\UndergroundTerrainSetup.cs"
    New-Item -ItemType Directory -Path "$validationPath\Assets\Scenes" -Force | Out-Null
    Copy-Item -LiteralPath "$repositoryPath\Assets\Scenes\SampleScene.unity", "$repositoryPath\Assets\Scenes\SampleScene.unity.meta" -Destination "$validationPath\Assets\Scenes"
    $validationMethod = if ($RenderUndergroundTerrain) { 'UndergroundTerrainValidation.Render' } else { 'UndergroundTerrainValidation.Run' }
    $logPath = Join-Path $repositoryPath 'Temp\UndergroundTerrainValidation.log'
}
if ($WorldMembership) {
    Copy-Item -LiteralPath "$PSScriptRoot\WorldMembershipValidation.cs" -Destination "$validationPath\Assets\Editor\WorldMembershipValidation.cs"
    New-Item -ItemType Directory -Path "$validationPath\Assets\Scenes" -Force | Out-Null
    Copy-Item -LiteralPath "$repositoryPath\Assets\Scenes\SampleScene.unity", "$repositoryPath\Assets\Scenes\SampleScene.unity.meta" -Destination "$validationPath\Assets\Scenes"
    $validationMethod = 'WorldMembershipValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\WorldMembershipValidation.log'
}
if ($AutonomousExcavation -or $ExcavationTrafficBenchmark -or $ExcavationTrafficBenchmarkWithStalls) {
    New-Item -ItemType Directory -Path "$validationPath\Assets\Scenes" -Force | Out-Null
    Copy-Item -LiteralPath "$repositoryPath\Assets\Scenes\SampleScene.unity", "$repositoryPath\Assets\Scenes\SampleScene.unity.meta" -Destination "$validationPath\Assets\Scenes"
    Copy-Item -LiteralPath "$PSScriptRoot\AutonomousExcavationValidation.cs" -Destination "$validationPath\Assets\Editor\AutonomousExcavationValidation.cs"
    $validationMethod = if ($ExcavationTrafficBenchmarkWithStalls) { 'AutonomousExcavationValidation.RunTrafficBenchmarkWithStalls' } elseif ($ExcavationTrafficBenchmark) { 'AutonomousExcavationValidation.RunTrafficBenchmark' } else { 'AutonomousExcavationValidation.Run' }
    $logPath = Join-Path $repositoryPath $(if ($ExcavationTrafficBenchmarkWithStalls) { 'Temp\ExcavationTrafficBenchmarkWithStalls.log' } elseif ($ExcavationTrafficBenchmark) { 'Temp\ExcavationTrafficBenchmark.log' } else { 'Temp\AutonomousExcavationValidation.log' })
}
if ($ExcavationReturn) {
    Copy-Item -LiteralPath "$PSScriptRoot\ExcavationReturnValidation.cs" -Destination "$validationPath\Assets\Editor\ExcavationReturnValidation.cs"
    $validationMethod = 'ExcavationReturnValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\ExcavationReturnValidation.log'
}
if ($WorldLayers -or $RenderWorldLayers -or $QueenAnt -or $AutonomousExcavation -or $ExcavationTrafficBenchmark -or $ExcavationTrafficBenchmarkWithStalls) {
    New-Item -ItemType Directory -Path "$validationPath\Assets\Prefabs", "$validationPath\Assets\Art" -Force | Out-Null
    Copy-Item -LiteralPath "$repositoryPath\Assets\Prefabs\QueenAnt.prefab", "$repositoryPath\Assets\Prefabs\QueenAnt.prefab.meta" -Destination "$validationPath\Assets\Prefabs"
    Copy-Item -LiteralPath "$repositoryPath\Assets\Art\QueenAnt.png", "$repositoryPath\Assets\Art\QueenAnt.png.meta" -Destination "$validationPath\Assets\Art"
}
if ($QueenAnt) {
    Copy-Item -LiteralPath "$repositoryPath\Assets\Editor\QueenAntEditor.cs", "$repositoryPath\Assets\Editor\AntMovementEditor.cs", "$PSScriptRoot\QueenAntValidation.cs", "$PSScriptRoot\QueenChamberValidation.cs" -Destination "$validationPath\Assets\Editor"
    $validationMethod = 'QueenAntValidation.Run'
    $logPath = Join-Path $repositoryPath 'Temp\QueenAntValidation.log'
}
if ($ValidationWorkspace -ne 'BorderValidation') {
    $logPath = Join-Path $validationPath (Split-Path $logPath -Leaf)
}
$validationArguments = @('-batchmode', '-projectPath', ('"' + $validationPath + '"'), '-executeMethod', $validationMethod, '-logFile', ('"' + $logPath + '"'))
$validationArguments += if ($RenderWorldLayers -or $RenderUndergroundTerrain) { '-force-d3d11' } else { '-nographics' }
$validationProcess = Start-Process -FilePath $UnityEditorPath -ArgumentList $validationArguments -WindowStyle Hidden -Wait -PassThru
Select-String -LiteralPath $logPath -Pattern '^ROUTE ', 'PORTAL CHECK', 'BORDER CHECK PASS:', 'TARGET CHECK PASS:', 'FRESH SCENT CHECK PASS:', 'RECOVERY CHECK PASS:', 'HOME EXIT CHECK PASS:', 'ANT AVOIDANCE CHECK PASS:', 'FOOD TRAIL CHECK PASS:', 'TRAIL DETECTION CHECK PASS:', 'TRAIL FOLLOW CHECK PASS:', 'VISION CHECK PASS:', 'PHASE52 CHECK PASS:', 'PHASE53 CHECK PASS:', 'PHASE6 CHECK PASS:', 'RETURN TRAIL CHECK PASS:', 'OBSTACLE SENSORY CHECK PASS:', 'NEST APPROACH CHECK PASS:', 'WORLD LAYER CHECK PASS:', 'WORLD LAYER CAPTURE:', 'TERRAIN CHECK PASS:', 'TERRAIN CAPTURE:', 'MEMBERSHIP CHECK PASS:', 'EXCAVATION CHECK PASS:', 'RETURN ROUTE CHECK PASS:', 'QUEEN CHECK PASS:', 'Exception:', 'error CS' | ForEach-Object { $_.Line }
if ($validationProcess.ExitCode -ne 0) { throw "Unity validation failed; inspect $logPath" }
