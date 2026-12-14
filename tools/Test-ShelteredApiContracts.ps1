[CmdletBinding()]
param(
    [string]$RepoRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
} else {
    $RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
}

$failures = New-Object "System.Collections.Generic.List[string]"
$script:contractCount = 0

function Read-RepoFile {
    param([string]$RelativePath)
    $absolutePath = Join-Path $RepoRoot $RelativePath
    if (-not (Test-Path -LiteralPath $absolutePath -PathType Leaf)) {
        $failures.Add("contract source is missing: $RelativePath")
        return ""
    }

    return Get-Content -LiteralPath $absolutePath -Raw
}

function Assert-Contains {
    param(
        [string]$Name,
        [string]$Text,
        [string]$Pattern,
        [string]$Message
    )

    $script:contractCount++
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($Text, $Pattern, [System.Text.RegularExpressions.RegexOptions]::Singleline)) {
        $failures.Add("${Name}: ${Message}")
    }
}

function Read-ContractMethod {
    param([string]$Text, [string]$Signature)
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing contract method: $Signature" }
    $open = $Text.IndexOf('{', $start)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $Text.Length) {
        if ($Text[$end] -eq '{') { $depth++ }
        if ($Text[$end] -eq '}') { $depth-- }
        $end++
    }
    return $Text.Substring($start, $end - $start)
}

function Assert-NotContains {
    param(
        [string]$Name,
        [string]$Text,
        [string]$Pattern,
        [string]$Message
    )

    $script:contractCount++
    if ([System.Text.RegularExpressions.Regex]::IsMatch($Text, $Pattern, [System.Text.RegularExpressions.RegexOptions]::Singleline)) {
        $failures.Add("${Name}: ${Message}")
    }
}

$contentRegistry = Read-RepoFile "ShelteredAPI\Content\ContentRegistry.cs"
$scenarioSmoke = Read-RepoFile "ShelteredAPI\Scenarios\Diagnostics\ScenarioPipelineSmokeTest.cs"
$actorContracts = Read-RepoFile "ModAPI\Actors\Abstractions\IActorSystem.cs"
$actorAuthoringCapabilities = Read-RepoFile "ModAPI\Actors\Authoring\ActorAuthoringCapabilities.cs"
$actorImpl = Read-RepoFile "ShelteredAPI\Actors\Internal\ActorSystemImpl.cs"
$actorModels = Read-RepoFile "ModAPI\Actors\Models\ActorModels.cs"
$saveRuntime = Read-RepoFile "ModAPI\Core\ISaveRuntimeAdapter.cs"
$saveSystem = Read-RepoFile "ModAPI\Persistence\SaveSystemImpl.cs"
$persistenceLifecycle = Read-RepoFile "ModAPI\Persistence\IModPersistenceLogic.cs"
$modRandom = Read-RepoFile "ModAPI\Core\ModRandom.cs"
$modRandomState = Read-RepoFile "ModAPI\Core\ModRandomState.cs"
$modManagerBase = Read-RepoFile "ModAPI\Core\ModManagerBase.cs"
$saveAdapter = Read-RepoFile "ShelteredAPI\Core\ShelteredSaveRuntimeAdapter.cs"
$saveProtection = Read-RepoFile "ShelteredAPI\Core\SaveProtection.cs"
$saveModels = Read-RepoFile "ShelteredAPI\Saves\Models.cs"
$saveMetadataReader = Read-RepoFile "ShelteredAPI\Saves\SaveInfoXmlMetadataReader.cs"
$saveRegistry = Read-RepoFile "ShelteredAPI\Saves\SaveRegistryCore.cs"
$saveManifestFacts = Read-RepoFile "ShelteredAPI\Saves\SaveManifestFacts.cs"
$saveRuntimeState = Read-RepoFile "ShelteredAPI\Saves\Runtime\SaveRuntimeState.cs"
$platformSaveOperationService = Read-RepoFile "ShelteredAPI\Saves\Runtime\PlatformSaveOperationService.cs"
$slotSelectionPatchCoordinator = Read-RepoFile "ShelteredAPI\Saves\Paging\SlotSelectionPatchCoordinator.cs"
$pagingManager = Read-RepoFile "ShelteredAPI\Saves\Paging\PagingManager.cs"
$condensePromptDialog = Read-RepoFile "ShelteredAPI\Saves\Paging\CondensePromptDialog.cs"
$nguiModalPrimitives = Read-RepoFile "ShelteredAPI\UI\NguiModalPrimitives.cs"
$supportBundle = Read-RepoFile "ShelteredAPI\Debugging\ShelteredSupportBundle.cs"
$vanillaSaveRouting = Read-RepoFile "ShelteredAPI\Saves\Runtime\VanillaSaveRouting.cs"
$bootstrap = Read-RepoFile "ShelteredAPI\Core\ShelteredApiRuntimeBootstrap.cs"
$apiIds = Read-RepoFile "ModAPI\Core\IGameHelper.cs"
$scenarioSaves = Read-RepoFile "ShelteredAPI\Saves\ScenarioSaves.cs"
$scenarioSaveGuards = Read-RepoFile "ShelteredAPI\Saves\ScenarioSaveIdGuards.cs"
$scenarioSaveLibrary = Read-RepoFile "ShelteredAPI\Scenarios\Application\Selection\ScenarioSaveLibrary.cs"
$scenarioDraftRepository = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringDraftRepository.cs"
$scenarioSerializer = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Serialization\ScenarioDefinitionSerializer.cs"
$scenarioDefinitionModel = Read-RepoFile "ShelteredAPI\Scenarios\Definitions\ScenarioDefinition.cs"
$scenarioLaunchPolicy = Read-RepoFile "ShelteredAPI\Scenarios\Application\Selection\ScenarioLaunchSetupPolicy.cs"
$scenarioLaunchCoordinator = Read-RepoFile "ShelteredAPI\Scenarios\Application\Selection\ScenarioLaunchCoordinator.cs"
$scenarioLoadingTransitionGuard = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Unity\ScenarioLoadingTransitionGuard.cs"
$scenarioLaunchSetupUi = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioLaunchSetupAuthoringSectionBuilder.cs"
$scenarioGuidedPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ShelteredCustomScenarioPatches.cs"
$scenarioAssetInventory = Read-RepoFile "ShelteredScenarioEditor\Application\Assets\ScenarioAssetInventoryService.cs"
$scenarioAssetInventoryMutations = Read-RepoFile "ShelteredScenarioEditor\Application\Assets\ScenarioAssetInventoryMutationService.cs"
$scenarioAssetInventoryVerification = Read-RepoFile "ShelteredScenarioEditor\Diagnostics\ScenarioAssetInventoryVerification.cs"
$scenarioAssetInventoryContent = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAssetInventoryContentBuilder.cs"
$scenarioPackagePlan = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioPackagePlan.cs"
$scenarioAuthorTestChecklistModel = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthorTestChecklist.cs"
$scenarioAuthorTestChecklistService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthorTestChecklistService.cs"
$scenarioAuthorTestChecklistSerializer = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Persistence\ScenarioAuthoringSidecarStore.cs"
$scenarioAuthorTestChecklistSection = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAuthorTestChecklistSectionBuilder.cs"
$scenarioAuthorTestChecklistVerification = Read-RepoFile "ShelteredScenarioEditor\Diagnostics\ScenarioAuthorTestChecklistVerification.cs"
$scenarioPlaytestOrchestrator = Read-RepoFile "ShelteredScenarioEditor\Application\Runtime\ScenarioPlaytestOrchestrator.cs"
$scenarioPlaytestVanillaUiService = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Unity\ScenarioPlaytestVanillaUiService.cs"
$scenarioEditorSession = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioEditorSession.cs"
$scenarioRuntimeBindingManager = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Unity\ShelteredScenarioRuntimeBindingManager.cs"
$scenarioRuntimeBindingPersistence = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Persistence\ScenarioRuntimeBindingPersistence.cs"
$scenarioRuntimeStateService = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioRuntimeStateService.cs"
$scenarioWinLossOutcomeService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioWinLossOutcomeService.cs"
$scenarioEndGamePresenter = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioEndGamePresenter.cs"
$scenarioVictoryPanel = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Runtime\ScenarioVictoryPanel.cs"
$scenarioRuntimeOutcomeVerification = Read-RepoFile "ShelteredAPI\Scenarios\Diagnostics\ScenarioRuntimeOutcomeVerification.cs"
$storyAuthoringCommand = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\StoryAuthoringCommand.cs"
$storyAuthoringCommandCatalog = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\StoryAuthoringCommandCatalog.cs"
$typedStoryAuthoringCommandHandler = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\TypedStoryAuthoringCommandHandler.cs"
$scenarioAuthoringCommandContract = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioAuthoringCommand.cs"
$scenarioCommandDispatcher = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioCommandDispatcher.cs"
$scenarioBuildPlacement = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioBuildPlacementAuthoringService.cs"
$assetPlacementCommands = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\AssetPlacementCommands.cs"
$scenarioJournalDefinition = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Journal\JournalDefinition.cs"
$scenarioJournalProvider = Read-RepoFile "ShelteredAPI\Scenarios\Application\Scheduling\ScenarioJournalScheduledActionProvider.cs"
$scheduledJournalRuntime = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScheduledJournalRuntimeService.cs"
$scenarioJournalPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioJournalPatches.cs"
$scenarioScheduleRuntimeCoordinator = Read-RepoFile "ShelteredAPI\Scenarios\Application\Scheduling\ScenarioScheduleRuntimeCoordinator.cs"
$scenarioSchedulePolicy = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Scheduling\ScenarioSchedulePolicy.cs"
$scenarioSchedulePolicyEvaluator = Read-RepoFile "ShelteredAPI\Scenarios\Application\Scheduling\ScenarioSchedulePolicyEvaluator.cs"
$scheduledWorldEventRuntime = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScheduledWorldEventRuntimeService.cs"
$scenarioWorldEventPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioWorldEventPatches.cs"
$scenarioWorldEventRuntimeState = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioWorldEventRuntimeState.cs"
$scenarioConversationRuntime = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioConversationRuntimeService.cs"
$scenarioConversationPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioConversationChatterPatches.cs"
$scenarioConversationProvider = Read-RepoFile "ShelteredAPI\Scenarios\Application\Scheduling\ScenarioConversationScheduledActionProvider.cs"
$scenarioConversationValidation = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Validation\ScenarioConversationValidationRule.cs"
$scenarioStationUpgradeService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioStationUpgradePropertyService.cs"
$scenarioBunkerApplyService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\BunkerApplyService.cs"
$scenarioEffectKind = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Effects\ScenarioEffectKind.cs"
$scenarioServiceCollectionExtensions = Read-RepoFile "ShelteredAPI\Scenarios\Composition\ServiceCollectionExtensions.cs"
$familyScenarioSerializer = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Serialization\FamilyScenarioSectionSerializer.cs"
$scenarioActorXmlSerializer = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Serialization\ScenarioActorXmlSerializer.cs"
$scenarioConditionRefModel = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Conditions\ScenarioConditionRef.cs"
$scenarioConditionKindModel = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Conditions\ScenarioConditionKind.cs"
$scenarioEffectDefinitionModel = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Effects\ScenarioEffectDefinition.cs"
$scenarioActorResolver = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioActorResolver.cs"
$scenarioApplyCoordinator = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioApplyCoordinator.cs"
$scenarioInventoryApplyService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\InventoryApplyService.cs"
$scenarioAuthoringInventoryProjectionService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringInventoryProjectionService.cs"
$scenarioCharacterEditorAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioCharacterEditorAuthoringService.cs"
$scenarioSurvivorAuthoringOperations = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioSurvivorAuthoringOperations.cs"
$scenarioSurvivorTraitConflictRules = Read-RepoFile "ShelteredAPI\Scenarios\Domain\People\ScenarioSurvivorTraitConflictRules.cs"
$scenarioValidator = Read-RepoFile "ShelteredAPI\Scenarios\Diagnostics\ScenarioValidator.cs"
$scenarioActorAuthoringRegistry = Read-RepoFile "ShelteredAPI\Actors\Authoring\ActorAuthoringCapabilityRegistry.cs"
$scenarioActorAuthoringStore = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioActorAuthoringFieldStore.cs"
$scenarioDevActorAuthoringProvider = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioDevActorAuthoringCapabilityProvider.cs"
$scenarioAuthoringContracts = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringContracts.cs"
$scenarioSpriteSwapRuleEditor = Read-RepoFile "ShelteredScenarioEditor\Application\Assets\ScenarioSpriteSwapRuleEditor.cs"
$scenarioSpriteSwapAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Assets\ScenarioSpriteSwapAuthoringService.cs"
$scenarioSpriteRuntimeMutationService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Assets\ScenarioSpriteRuntimeMutationService.cs"
$scenarioAuthoringCaptureService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringCaptureService.cs"
$scenarioLiveShelterObjectCatalog = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioLiveShelterObjectCatalog.cs"
$scenarioAuthoringSelectionService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringSelectionService.cs"
$scenarioWorldObjectDisplayNames = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioWorldObjectDisplayNameResolver.cs"
$scenarioHierarchyContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioHierarchyAuthoringContentBuilder.cs"
$scenarioBunkerDraftService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioBunkerDraftService.cs"
$scenarioGameplayScheduleAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioGameplayScheduleAuthoringService.cs"
$scenarioCastMemberReferenceCatalog = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioCastMemberReferenceCatalog.cs"
$scenarioEventAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioEventAuthoringService.cs"
$scenarioStoryAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioStoryAuthoringService.cs"
$scenarioStoryAuthoringTypedService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioStoryAuthoringService.Typed.cs"
$scenarioEditorController = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioEditorController.cs"
$scenarioAuthoringCommandHandlers = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioAuthoringCommandHandlers.cs"
$scenarioBaseModeReloadService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringBaseModeReloadService.cs"
$scenarioOpeningCutsceneAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioOpeningCutsceneAuthoringService.cs"
$scenarioRngPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioRngPatches.cs"
$scenarioSeedPolicy = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioSeedPolicy.cs"
$shelteredApiRuntimeBootstrap = Read-RepoFile "ShelteredAPI\Core\ShelteredApiRuntimeBootstrap.cs"
$scenarioAuthoringBootstrapService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringBootstrapService.cs"
$scenarioAuthoringSessionLifecycle = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringSessionLifecycleService.cs"
$scenarioAuthoringPauseService = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Unity\ScenarioAuthoringPauseService.cs"
$scenarioOpeningCutsceneAuthoringService = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioOpeningCutsceneAuthoringService.cs"
$familyApplyService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\FamilyApplyService.cs"
$scheduledSurvivorRuntimeService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScheduledSurvivorRuntimeService.cs"
$scenarioFamilyMemberFactory = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioFamilyMemberFactory.cs"
$scenarioFutureSurvivorRecruitBindingService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioFutureSurvivorRecruitBindingService.cs"
$shelteredCustomScenarioPatches = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ShelteredCustomScenarioPatches.cs"
$scenarioVerification = Read-RepoFile "ShelteredScenarioEditor\Diagnostics\ScenarioEditorFrameworkVerification.cs"
$scenarioSuppliesPresetCatalog = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\Supplies\ScenarioSuppliesPresetCatalog.cs"
$scenarioSuppliesInventoryNormalizer = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\Supplies\ScenarioSuppliesInventoryNormalizer.cs"
$scenarioSuppliesBalanceEstimator = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\Supplies\ScenarioSuppliesBalanceEstimator.cs"
$scenarioSuppliesContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioSuppliesAuthoringContentBuilder.cs"
$scenarioSuppliesWorkspaceBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Workspace\ScenarioSuppliesWorkspaceViewModelBuilder.cs"
$scenarioSuppliesWorkspaceVerification = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Workspace\ScenarioSuppliesWorkspaceVerification.cs"
$seamGuard = Read-RepoFile "ShelteredAPI\Infrastructure\SeamGuard.cs"
$scenarioPlayStartReadiness = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioPlayStartReadiness.cs"
$scenarioAuthoringFacade = Read-RepoFile "ShelteredAPI\Scenarios\Public\ShelteredScenarioAuthoring.cs"
$scenarioRuntimeFacade = Read-RepoFile "ShelteredAPI\Scenarios\Public\ShelteredScenarioRuntime.cs"
$scenarioPreviewSession = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\Preview\ScenarioPreviewSession.cs"
$scenarioPreviewSessionHost = Read-RepoFile "ShelteredScenarioEditor\Application\Runtime\ScenarioPreviewSessionHost.cs"
$scenarioStoryFlowAnalyzer = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Validation\ScenarioStoryFlowValidationAnalyzer.cs"
$scenarioMapProjectionFieldCatalog = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Runtime\ScenarioMapProjectionFieldCatalog.cs"
$scenarioAuthoringPresentationBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAuthoringPresentationBuilder.cs"
$scenarioCastWorkspaceBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Workspace\ScenarioCastWorkspaceViewModelBuilder.cs"
$scenarioCastWorkspaceViewModelBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Workspace\ScenarioCastWorkspaceViewModelBuilder.cs"
$scenarioSurvivorWorkspaceDocumentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Workspace\ScenarioSurvivorWorkspaceDocumentBuilder.cs"
$scenarioAuthoringWindowRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellWindowImguiRenderer.cs"
$scenarioAuthoringShellRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAuthoringShellImguiRenderModule.cs"
$scenarioAuthoringTooltipRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellTooltipImguiRenderer.cs"
$scenarioAuthoringAnimationService = Read-RepoFile "ShelteredScenarioEditor\Presentation\UiKit\Animation\ScenarioAuthoringShellAnimationService.cs"
$scenarioStageNavigation = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\StageNavigationViewModelBuilder.cs"
$scenarioAuthoringWindowRegistry = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Windows\ScenarioAuthoringWindowRegistry.cs"
$scenarioRendererActionManifest = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAuthoringRendererActionManifest.cs"
$scenarioAuthoringTutorialRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellTutorialImguiRenderer.cs"
$scenarioAssetBrowserUx = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAssetBrowserUx.cs"
$scenarioAssetBrowserRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellAssetBrowserImguiRenderer.cs"
$scenarioGlobalSearchRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellGlobalSearchImguiRenderer.cs"
$scenarioAssetAuthoringContent = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAssetAuthoringContentBuilder.cs"
$scenarioWeatherEffectCatalog = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Assets\ScenarioWeatherEffectSpriteCatalogService.cs"
$scenarioUiStyleSheet = Read-RepoFile "ShelteredScenarioEditor\Presentation\UiKit\ScenarioUiStyleSheet.cs"
$scenarioUiAtlasSkin = Read-RepoFile "ShelteredScenarioEditor\Presentation\UiKit\Textures\ScenarioUiAtlasSkin.cs"
$scenarioCastMemberPickerBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioCastMemberPickerBuilder.cs"
$scenarioStoryCharacterActorLinkSectionBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryCharacterActorLinkSectionBuilder.cs"
$scenarioStoryFocusedEditorDocumentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryFocusedEditorDocumentBuilder.cs"
$scenarioWorldEventFocusedEditorDocumentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioWorldEventFocusedEditorDocumentBuilder.cs"
$scenarioQuestAuthoringContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioQuestAuthoringContentBuilder.cs"
$scenarioWorkflowAuthoringContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioWorkflowAuthoringContentBuilder.cs"
$scenarioWinLossCommandHandler = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioWinLossCommandHandler.cs"
$stationUpgradeCommand = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\StationUpgradeCommand.cs"
$eventAuthoringCommand = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\EventAuthoringCommand.cs"
$scenarioCharacterAppearanceService = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Assets\ScenarioCharacterAppearanceService.cs"
$scenarioEditorCharacterAppearanceService = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Assets\ScenarioEditorCharacterAppearanceService.cs"
$modApiPaths = Read-RepoFile "ModAPI\Core\ModApiPaths.cs"
$scenarioCatalog = Read-RepoFile "ShelteredAPI\Scenarios\Definitions\ScenarioCatalog.cs"
$scenarioDefinitionComposition = Read-RepoFile "ShelteredAPI\Scenarios\Composition\ServiceCollectionExtensions.cs"
$scenarioPackageInstaller = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioPackageInstaller.cs"
$scenarioAuthoringModule = Read-RepoFile "ShelteredScenarioEditor\Composition\ScenarioAuthoringModule.cs"
$scenarioPublishCommandHandler = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioPublishCommandHandler.cs"
$scenarioPublishAuthoringContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioPublishAuthoringContentBuilder.cs"
$scenarioTimelineBuilder = Read-RepoFile "ShelteredScenarioEditor\Application\Timeline\ScenarioTimelineBuilder.cs"
$scenarioTimelineNavigationService = Read-RepoFile "ShelteredScenarioEditor\Application\Timeline\ScenarioTimelineNavigationService.cs"
$scenarioOverviewAuthoringContentBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioOverviewAuthoringContentBuilder.cs"
$scenarioStatusBarViewModelBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\StatusBarViewModelBuilder.cs"
$gateConditionValidationRule = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Validation\GateConditionValidationRule.cs"
$schedulingValidationRule = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Validation\SchedulingValidationRule.cs"
$scenarioModDependencyDetector = Read-RepoFile "ShelteredScenarioEditor\Application\Compatibility\ScenarioModDependencyDetector.cs"
$scenarioModReferenceReason = Read-RepoFile "ShelteredAPI\Scenarios\Domain\Compatibility\ScenarioModReferenceReason.cs"
$runtimeOrchestrator = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioRuntimeOrchestrator.cs"
$runtimeContracts = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioRuntimeContracts.cs"
$scenarioTestConsole = Read-RepoFile "ShelteredScenarioEditor\Application\Runtime\ScenarioTestConsoleService.cs"
$scenarioExecutionLog = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\ScenarioRuntimeExecutionLog.cs"
$scenarioTestConsoleContent = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioTestConsoleAuthoringContentBuilder.cs"
Assert-Contains 'test console hides consumed actions from upcoming' $scenarioTestConsoleContent 'BuildUpcomingItems\(ScenarioDefinition definition, ScenarioRuntimeSnapshot runtimeState, bool active\).*!IsOnceConsumed\(runtimeState, action\)' 'Upcoming actions should omit succeeded once-only entries through the detached preview snapshot.'
Assert-Contains 'test console disables consumed fire-now actions' $scenarioTestConsoleContent 'consumed \? "Fired: " \+ Display\(action\) : "Fire now: ".*active && !consumed.*Once-only action already consumed\.' 'Fire-now controls should expose and disable consumed once-only entries.'
$scenarioPublishContent = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioPublishAuthoringContentBuilder.cs"
Assert-Contains 'runtime pending excludes vanilla story routes' $scenarioPublishContent '!includeStoryRoutes && entry != null && string\.Equals\(entry\.Source, "flow".*BuildTimelineItems\(definition, ScenarioPublishAuthoringContentBuilder\.GetRuntimeState\(_previewSession\), _timelineBuilder, false\)' 'The pending-action panel should not mislabel vanilla dialogue routes as scheduler-owned pending actions.'
$scenarioTestConsoleCommands = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioTestConsoleCommandHandler.cs"
$catalogRefreshCoordinator = Read-RepoFile "ShelteredAPI\Scenarios\Definitions\ScenarioDefinitionCatalogRefreshCoordinator.cs"
$scenarioDefinitionModule = Read-RepoFile "ShelteredAPI\Scenarios\Composition\ScenarioDefinitionModule.cs"
$deferredPatchCoordinator = Read-RepoFile "ModAPI\Harmony\DeferredPatchCoordinator.cs"
$unityLogFilter = Read-RepoFile "ModAPI\Core\UnityLogFilter.cs"
$pluginRunner = Read-RepoFile "ModAPI\Core\PluginRunner.cs"
$shelteredLogNormalizers = Read-RepoFile "ShelteredAPI\Core\ShelteredUnityLogNormalizers.cs"
$nexusInstallService = Read-RepoFile "Manager\Core\Services\NexusInstallService.cs"
$nexusModsTab = Read-RepoFile "Manager\Views\NexusModsTab.cs"
$pluginManager = Read-RepoFile "ModAPI\Core\PluginManager.cs"
$runtimeApiCompatibility = Read-RepoFile "ModAPI\Core\RuntimeApiCompatibility.cs"
$modAbout = Read-RepoFile "ModAPI\Core\ModAbout.cs"
$shelteredSaves = Read-RepoFile "ShelteredAPI\Saves\ShelteredSaves.cs"
$runtimeUiContracts = Read-RepoFile "ShelteredAPI\UI\Runtime\RuntimeUiContracts.cs"
$runtimeObjectPanels = Read-RepoFile "ShelteredAPI\UI\Internal\Runtime\RuntimeObjectPanelRegistry.cs"
$uiFacade = Read-RepoFile "ShelteredAPI\UI\ShelteredUI.cs"
$uiExtensionContracts = Read-RepoFile "ShelteredAPI\UI\UIExtensionContracts.cs"
$uiExtensionService = Read-RepoFile "ShelteredAPI\UI\Internal\UIExtensionService.cs"
$uiTakeover = Read-RepoFile "ShelteredAPI\UI\UITakeover.cs"
$shelteredStores = Read-RepoFile "ShelteredAPI\Storage\ShelteredStores.cs"
$characterItemContracts = Read-RepoFile "ShelteredAPI\Storage\CharacterItemAssignmentContracts.cs"
$characterItemAssignments = Read-RepoFile "ShelteredAPI\Storage\CharacterItemAssignments.cs"
$shelteredCharacterItems = Read-RepoFile "ShelteredAPI\Storage\ShelteredCharacterItems.cs"
$shelteredCooking = Read-RepoFile "ShelteredAPI\Workstations\ShelteredCooking.cs"
$cookingContracts = Read-RepoFile "ShelteredAPI\Workstations\CookingWorkstationContracts.cs"
$runtimeTimedWorkJob = Read-RepoFile "ShelteredAPI\Workstations\RuntimeTimedWorkJob.cs"
$playerQueueContracts = Read-RepoFile "ShelteredAPI\Queues\PlayerQueueContracts.cs"
$shelteredQueues = Read-RepoFile "ShelteredAPI\Queues\ShelteredQueues.cs"
$playerQueueRuntime = Read-RepoFile "ShelteredAPI\Queues\Internal\PlayerQueueRuntime.cs"
$playerQueuePatches = Read-RepoFile "ShelteredAPI\Queues\Internal\PlayerQueuePatches.cs"

Assert-Contains "content ID stability" $contentRegistry "StableContentIdHash" "custom content IDs must use an explicit deterministic hash helper."
Assert-NotContains "content ID stability" $contentRegistry "seed\.GetHashCode\(" "custom content IDs must not use string.GetHashCode because it is not a stable public contract."
Assert-Contains "content ID stability" $contentRegistry "CustomItemTypeStart\s*=\s*10000" "custom item ID range start changed or is missing."
Assert-Contains "content ID stability" $contentRegistry "CustomItemTypeRange\s*=\s*900000" "custom item ID range width changed or is missing."

Assert-Contains "scenario XML round-trip" $scenarioSmoke "serializer\.ToXml\(definition\).*serializer\.FromXml\(xml\)" "smoke harness must serialize and deserialize the same scenario definition."
Assert-Contains "scenario XML round-trip" $scenarioSmoke "ScenarioDefinitionComparer\.AreEquivalent" "round-trip smoke test must compare the original and deserialized definitions."

# TOURCALM: unresolved, off-screen, and full-surface targets collapse to the
# same no-target path before any border, pointer, click, or cutout is rendered.
Assert-Contains "scenario tutorial no-target normalization" $scenarioAuthoringTutorialRenderer "NormalizeSpotlightTargetRect\(.*float\.IsNaN\(targetRect\.x\).*float\.IsInfinity\(targetRect\.height\).*!HasSpotlightTarget\(targetRect\).*!targetRect\.Overlaps\(availableRect\).*IsFullSurfaceSpotlightTarget\(targetRect, availableRect\).*return ZeroRect\(\)" "tutorial/tour targets that cannot identify a visible control must normalize to no target."
Assert-Contains "scenario tutorial large-target suppression" $scenarioAuthoringTutorialRenderer "return \(coverX \* coverY\) >= 0\.35f \|\| \(coverX >= 0\.6f && coverY >= 0\.5f\);" "large tutorial/tour targets must suppress the cutout by area or paired broad dimensions without rejecting tall, narrow controls."
Assert-Contains "scenario tutorial no-target draw gate" $scenarioAuthoringTutorialRenderer "bool hasTarget = HasSpotlightTarget\(targetRect\);.*if \(hasTarget\)\s*DrawSpotlightBorder.*if \(hasTarget\)\s*DrawSpotlightPointer" "highlight and pointer drawing must share the normalized has-target gate."
Assert-Contains "scenario tutorial pointer overlap" $scenarioAuthoringTutorialRenderer "cardRect\.Overlaps\(targetRect\).*return;" "spotlight pointer lines must not draw through overlapping cards and controls."
Assert-Contains "scenario tutorial calm pulse" $scenarioAuthoringTutorialRenderer "float pulse = 0\.70f \+ \(Mathf\.Sin\(Time\.realtimeSinceStartup \* 2\.1f\) \* 0\.15f\)" "spotlight breathing must stay slow and between 0.55 and 0.85 alpha."
Assert-NotContains "scenario tutorial harsh field flash" $scenarioAuthoringTutorialRenderer "GUI\.Box\([^;]*Styles\.Field\)|Time\.realtimeSinceStartup \* 5f|new GUIStyle" "spotlight/card rendering must not use the filled Field box, fast flash, or per-frame GUIStyle allocation."
Assert-Contains "scenario metadata contract" $scenarioSmoke "RunMetadataContract\(\)" "smoke harness must cover saved metadata reload."
Assert-Contains "scenario metadata contract" $scenarioSmoke "Metadata placeholder validation contract failed" "smoke harness must cover placeholder metadata warnings."
Assert-Contains "scenario metadata XML" $scenarioSerializer "Credits.*Tags" "scenario XML must persist credits and optional tags."
Assert-Contains "launch setup schema" $scenarioDefinitionModel 'ScenarioLaunchSetupMode.*FullSetup.*Direct.*Guided.*ScenarioDifficultyCategoryIds.*rain.*resources.*breach.*faction.*mood.*map-size.*fog' "launch setup must expose stable vanilla difficulty category ids and all three launch modes."
Assert-Contains "launch setup XML" $scenarioSerializer 'launchSetupSerializer\.Read\(Child\(root, "LaunchSetup"\)\).*launchSetupSerializer\.Write\(writer, definition\.LaunchSetup\)' "LaunchSetup must round-trip through the section serializer pattern."
Assert-Contains "direct launch policy" $scenarioLaunchCoordinator 'launchMode == ScenarioLaunchSetupMode\.Direct.*BeginDirectScenarioTransition.*directDefinition' "Direct mode must route PLAY through the existing direct scene transition with the authored definition."
Assert-Contains "direct launch fade ownership" $scenarioLaunchCoordinator 'BeginDirectSceneTransition\(sceneName, launchTargetLabel, virtualSaveType, definition, true\).*if \(ownsDirectLaunchFadeHandoff\).*OwnDirectLaunchTransition' "only the published direct PLAY route must register ownership of the fade handoff."
Assert-Contains "direct launch fade completion" $scenarioLoadingTransitionGuard 'OwnsDirectLaunchFadeForScene\(activeSceneName\).*FadeFromBlack\(true\)' "the owned direct launch must complete through vanilla FadeManager fade-in rather than force-popping the panel."
Assert-NotContains "direct launch fade completion" $scenarioLoadingTransitionGuard 'PopPanel\(' "the direct-launch handoff must leave FadePanel removal to vanilla OnFadeFinished."
Assert-Contains "direct authored difficulty" $scenarioLaunchPolicy 'StoreMenuDifficultySettings.*ScenarioDifficultyCategoryIds\.Rain.*ScenarioDifficultyCategoryIds\.Fog' "Direct launch must apply all seven authored vanilla difficulty values."
Assert-Contains "guided category locks" $scenarioGuidedPatches 'TryGetPendingGuidedDefinition.*ApplyFixed.*CanChange.*\(authored\)' "Guided launch must pre-set fixed categories, block their controls, and show the authored note."
Assert-Contains "play experience shell payload" $scenarioLaunchSetupUi 'Id = "publish_play_experience".*Expanded = false' "Publish must expose a compact collapsible Play Experience group."
Assert-Contains "play experience shell actions" $scenarioLaunchSetupUi 'ShellUxCommand\.LaunchValue\(.*ShellUxCommand\.LaunchSelectable\(.*ShellUxCommand\.SetLaunchMode\(' "Play Experience must expose typed mode, value, and lock actions to the semantic harness manifest."
Assert-Contains "launch policy verification" $scenarioVerification 'Scenario\.LaunchPolicy.*Scenario\.LegacyLaunch.*Unknown launch difficulty category' "framework verification must cover LaunchSetup round-trip, legacy defaulting, and unknown-id warnings."

Assert-Contains "actor component ownership" $actorContracts "Set\(ActorId actorId, IActorComponent component, string sourceModId\)" "component writes must include sourceModId ownership."
Assert-Contains "actor component ownership" $actorContracts "Remove\(ActorId actorId, string componentId, string sourceModId\)" "component removals must include sourceModId ownership."
Assert-Contains "actor component ownership" $actorImpl "IsOwnedComponentId\(componentId, sourceModId\)" "implementation must validate component ID ownership."
Assert-Contains "actor component ownership" $actorModels "OwnerModId" "serialized component entries must preserve owner mod IDs."

Assert-Contains "actor serialization migration" $actorContracts "int CurrentSchemaVersion" "serialization service must expose a schema version."
Assert-Contains "actor serialization migration" $actorImpl "envelope\.SchemaVersion\s*=\s*CurrentSchemaVersion" "exports must stamp the current schema version."
Assert-Contains "actor serialization migration" $actorImpl "ImportJson\(string json\)" "actor serialization must keep an import path for migration."
Assert-Contains "actor serialization migration" $actorImpl "serializer\.Deserialize\(entry\.PayloadJson.*entry\.Version\)" "component import must pass stored component versions to serializers."

Assert-Contains "save API behavior" $saveRuntime "NullSaveRuntimeAdapter" "save runtime must have a null adapter for unavailable runtime behavior."
Assert-Contains "saveRuntime behavior" $saveRuntime "GetCurrentSaveContext\(\).*return null" "null save runtime context must be explicit."
Assert-Contains "persistence lifecycle behavior" $persistenceLifecycle "interface IModPersistenceLifecycle" "neutral persistence must expose the opt-in complete lifecycle contract."
Assert-Contains "persistence lifecycle behavior" $persistenceLifecycle "PrepareForSave\(IModSaveContext context\).*RestoreAfterLoad\(IModSaveContext context\).*ValidateAfterLoad\(IModSaveContext context,\s*out string diagnosticMessage\)" "complete lifecycle contract must retain prepare, restore, and validation hooks."
Assert-Contains "persistence lifecycle behavior" $saveSystem "state\.Loaded \|\| state\.Migrated \|\| state\.Defaulted" "restore and validation must cover loaded, migrated, and registered-default data."
Assert-Contains "persistence lifecycle behavior" $saveSystem "_preparedLoadKey.*BuildLoadKey\(saveContext, rootPath\).*_afterLoadCallbacksApplied" "load callbacks must remain scoped and suppressed by active save context."
Assert-Contains "persistence lifecycle behavior" $saveSystem "status=skipped-no-active-save-context" "persistence diagnostics must report skipped operations when no save context is active."
Assert-Contains "persistence lifecycle behavior" $saveSystem 'statuses\.Add\("loaded"\).*statuses\.Add\("missing"\).*statuses\.Add\("migrated"\).*statuses\.Add\("defaulted"\).*statuses\.Add\("failed-deserialize"\).*statuses\.Add\("validation-passed"\).*statuses\.Add\("validation-failed"\).*statuses\.Add\("callback-failure"\)' "load diagnostics must report stable per-key lifecycle states."
Assert-Contains "save API behavior" $saveAdapter "GetCurrentSaveContext\(\)" "Sheltered adapter must implement current save context resolution."
Assert-Contains "save API behavior" $saveAdapter "new ModSaveContext" "Sheltered adapter must return neutral ModSaveContext DTOs."
Assert-Contains "save API behavior" $saveAdapter "TryCreateVanillaSaveContext" "Sheltered adapter must route vanilla save types through explicit context mapping."
Assert-Contains "save API behavior" $vanillaSaveRouting "SaveManager\.SaveType\.Slot1.*StandardStorageScenarioId.*1.*Slot1" "standard vanilla slot 1 must continue to use Standard/Slot_1 context."
Assert-Contains "save API behavior" $vanillaSaveRouting "SaveManager\.SaveType\.SlotSurrounded.*VanillaSurroundedStorageScenarioId.*1.*VanillaSurroundedSaveId.*4" "Surrounded vanilla save must use Surrounded/Slot_1 sidecar context and vanilla file slot 4."
Assert-Contains "save API behavior" $vanillaSaveRouting "SaveManager\.SaveType\.SlotStasis.*VanillaStasisStorageScenarioId.*1.*VanillaStasisSaveId.*5" "Stasis vanilla save must use Stasis/Slot_1 sidecar context and vanilla file slot 5."
Assert-Contains "save API behavior" $saveAdapter "currentType == SaveManager\.SaveType\.Invalid \|\| currentType == SaveManager\.SaveType\.GlobalData\).*return null" "GlobalData and Invalid save contexts must remain null."
Assert-NotContains "save API behavior" $saveAdapter "SaveTypeToSlotIndex|\(int\)saveType" "vanilla context routing must not derive Surrounded/Stasis slots from SaveType numeric values."
Assert-Contains "save API behavior" $saveAdapter "VanillaSaveRouting\.TryGetRoute" "Sheltered adapter must use centralized vanilla save routing."
Assert-Contains "save protection behavior" $saveProtection "ResolveVanillaManifestContext" "save protection must explicitly map vanilla save types to manifest contexts."
Assert-Contains "save protection behavior" $saveProtection "VanillaSaveRouting\.TryGetRoute" "save protection must use centralized vanilla save routing."
Assert-Contains "save protection behavior" $saveProtection "SaveStorageRouter\.UpdateSlotManifest\(context\.ScenarioId,\s*context\.AbsoluteSlot" "save protection must write manifests through the resolved scenario context."
Assert-Contains "save manifest facts" $saveModels 'public string saveScopeId;.*public string saveId;.*public string customScenarioId;.*public string modApiVersion;.*public string shelteredApiVersion;.*public bool hasMapSize;.*public int mapSize;.*public string queueFactsStatus\s*=.*public string restoreFactsStatus\s*=' "slot manifests must retain concrete save, API, map, queue, and restore fact fields."
Assert-Contains "save manifest facts" $saveModels "public string requiredModApiVersion;.*public string requiredShelteredApiVersion;" "saved mod records must retain effective API compatibility declarations."
$readSaveFields = Read-ContractMethod $saveMetadataReader 'private static void ReadFields('
Assert-Contains "save manifest facts" $readSaveFields 'string mapSize\s*=\s*read\("mapSize"\);\s*target\.hasMapSizeMetadata\s*=\s*mapSize\s*!=\s*null;' "map-size facts must be recorded only when map metadata exists in the saved XML."
Assert-Contains "save manifest facts" $saveRegistry "SaveManifestFacts\.ApplyStorageIdentityFacts\(manifest,\s*scenarioId,\s*absoluteSlot\)" "all persisted slot manifests must receive routed save identity and restore facts."
Assert-Contains "scenario save active directory scope" $saveRegistry 'Directory\.GetDirectories\(scenarioRoot, "\*", SearchOption\.TopDirectoryOnly\).*TryGetActiveSlotNumber\(scenarioRoot, dir.*Path\.GetDirectoryName\(candidate\).*directoryName\[0\] == ''_''' "scenario save enumeration must accept only direct active Slot_* children and exclude trash/quarantine descendants."
Assert-Contains "save manifest facts" $saveRegistry 'root\.Set\("modApiVersion".*root\.Set\("shelteredApiVersion".*root\.Set\("queueFactsStatus".*root\.Set\("restoreFactsStatus"' "new manifest fields must be serialized additively."
Assert-Contains "save manifest facts" $saveModels 'public string source;.*public int sourceSlot;.*public uint sourceVanillaCrc32;.*public string sourceVanillaLastWriteUtc;' "slot manifests must retain mirrored-vanilla source metadata fields."
Assert-Contains "save manifest facts" $saveRegistry 'root\.Set\("source".*root\.Set\("sourceSlot".*root\.Set\("sourceVanillaCrc32".*root\.Set\("sourceVanillaLastWriteUtc"' "mirrored-vanilla source metadata must be serialized additively."
Assert-Contains "vanilla mirror divergence" $saveRegistry "CompareStandardVanillaMirror.*MissingMirror.*InSync.*Diverged" "standard vanilla mirror comparison must distinguish missing mirrors, matching mirrors, and divergent mirrors."
Assert-Contains "vanilla mirror divergence" $saveRegistry "ByteArraysEqual\(result\.VanillaXmlBytes,\s*result\.MirrorXmlBytes\)" "vanilla mirror comparison must compare decrypted vanilla XML bytes against mirror XML bytes."
Assert-Contains "vanilla mirror divergence" $slotSelectionPatchCoordinator "VanillaMirrorConflictDialog\.Show" "divergent vanilla mirrors must prompt before loading either state."
Assert-Contains "vanilla mirror divergence" $slotSelectionPatchCoordinator "WriteStandardVanillaMirrorFromVanilla\(.*true.*load-vanilla-state" "choosing vanilla state must overwrite the XML mirror only after a backup path is requested."
Assert-Contains "vanilla mirror divergence" $slotSelectionPatchCoordinator "BackupVanillaBeforeOverwrite\(comparison\.SaveType\).*QueueVerifiedVanillaMirrorLoad" "choosing edited XML must back up the vanilla dat before queuing the mirrored load."
Assert-Contains "vanilla page refresh registry reuse" $saveRegistry "return ExpandedVanillaSaves\.GetBySlot\(slotNumber\)" "page-zero vanilla refreshes must reuse the shared Standard registry instead of reparsing every save directory on each page turn."
Assert-Contains "vanilla mirror save sync" $saveRuntimeState "SetActiveMirroredVanillaSession" "runtime state must record active mirrored vanilla sessions."
Assert-Contains "vanilla mirror save sync" $platformSaveOperationService "TryGetActiveMirroredVanillaSessionFor.*SaveActiveMirroredVanillaSession" "platform saves must route active mirrored vanilla sessions through the dual-write path."
Assert-Contains "vanilla mirror save sync" $platformSaveOperationService "SaveStorageRouter\.SaveGameplayData\(scenarioId,\s*active\.id.*_inner\.PlatformSave\(type" "mirrored vanilla saves must write both the SMM XML mirror and the original platform save path."
Assert-Contains "save manifest facts" $saveManifestFacts "ScenarioSaveIdGuards\.IsReservedStorageId\(scopeId\)" "custom scenario identity must be derived from concrete non-reserved save scopes."
Assert-Contains "save manifest facts" $saveManifestFacts '"ShelteredAPI\.Map\.ShelteredMap".*"GetCurrentContext"' "runtime map facts must be safely probed when the optional map facade is present."
Assert-Contains "save manifest facts" $saveRegistry 'root\.Set\("runtimeMapFactsStatus".*root\.Set\("runtimeMapScaleFactor".*root\.Set\("mapSeed"' "runtime map size, scale, and seed facts must be persisted additively."

Assert-Contains "support bundle" $supportBundle "public static SupportBundleSnapshot Capture\(\)" "support bundle facade must expose structured snapshot capture."
Assert-Contains "support bundle" $supportBundle "public static string ExportJson\(SupportBundleRequest request\)" "support bundle facade must expose JSON export."
Assert-Contains "support bundle" $supportBundle "MMLog\.GetRecentEntries" "support bundle must gather recent runtime logs."
Assert-Contains "support bundle" $supportBundle "UnityLogFilter" "support bundle must safely probe Unity log suppression counts."
Assert-Contains "support bundle" $supportBundle '"ModAPI\.Core\.ModRandom".*"CurrentSeed".*"CurrentStep"' "support bundle must gather available public random seed facts without requiring optional members."
Assert-Contains "support bundle" $supportBundle '"GetLatestReport"' "support bundle must consume a public patch report snapshot when present."
Assert-Contains "support bundle" $supportBundle '"GetDiagnostics"' "support bundle must consume public background-work diagnostics when present."
Assert-Contains "support bundle" $supportBundle '"ShelteredAPI\.Queues\.ShelteredQueues"' "support bundle must report when owner-scoped queue snapshots are installed without inventing save-wide queue facts."
Assert-Contains "support bundle" $supportBundle 'No public patch report snapshot is available' "support bundle must explicitly degrade when patch reports are unavailable."
Assert-Contains "support bundle" $supportBundle 'No public background-work diagnostics snapshot is available' "support bundle must explicitly degrade when background diagnostics are unavailable."
Assert-NotContains "support bundle" $supportBundle "CapabilityRegistry|Capabilities" "support diagnostics must not introduce a broad capability registry."

Assert-Contains "deterministic random API" $modRandom "GetStream\(string modId,\s*string featureId\)" "ModRandom must expose canonical per-mod feature streams."
Assert-Contains "deterministic random API" $modRandom "ResetForSaveSeed\(int seed,\s*RandomnessMode mode" "ModRandom must expose explicit save-seed reset semantics."
Assert-Contains "deterministic random persistence" $modRandom "snapshot\.StreamNames.*snapshot\.StreamStates.*snapshot\.StreamSteps" "ModRandom snapshots must preserve named stream identities and state."
Assert-Contains "deterministic random persistence" $modRandomState "ModRandom\.ResetForSaveSeed\(data\.masterSeed,\s*mode\)" "seed-reuse loads must explicitly reset named streams from the saved seed."
Assert-Contains "deterministic random manager routing" $modManagerBase 'string featureId\s*=\s*"manager:"' "ModManagerBase streams must remain distinct for separate manager types."
Assert-Contains "deterministic random manager routing" $modManagerBase "ModRandom\.GetStream\(modId,\s*featureId\)" "ModManagerBase must use canonical named streams."
Assert-NotContains "deterministic random manager routing" $modManagerBase "GetHashCode\(" "ModManagerBase deterministic streams must not use process-dependent string hashing."

Assert-Contains "bootstrap registration diagnostics" $apiIds "GameRuntime\." "canonical GameRuntime IDs must remain defined in ModAPI."
Assert-Contains "bootstrap registration diagnostics" $bootstrap "RegisterApi\(GameRuntimeApiIds\." "bootstrap must register canonical GameRuntime IDs."
Assert-Contains "bootstrap registration diagnostics" $bootstrap "RegisterApi\(ShelteredApiAliasIds\." "bootstrap must register ShelteredAPI aliases for compatibility."
Assert-Contains "bootstrap registration diagnostics" $bootstrap "ShelteredContent\.Service" "bootstrap must register the facade-backed Sheltered content service."

Assert-Contains "scenario save guard" $scenarioSaveGuards 'StandardStorageScenarioId\s*=\s*"Standard"' "reserved Standard save storage id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaSurroundedScenarioId\s*=\s*"Vanilla\.Surrounded"' "reserved Surrounded scenario id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaStasisScenarioId\s*=\s*"Vanilla\.Stasis"' "reserved Stasis scenario id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaSurroundedStorageScenarioId\s*=\s*"Surrounded"' "reserved Surrounded storage id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaStasisStorageScenarioId\s*=\s*"Stasis"' "reserved Stasis storage id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaSurroundedSaveId\s*=\s*"vanilla_surrounded"' "reserved Surrounded save id must be centralized."
Assert-Contains "scenario save guard" $scenarioSaveGuards 'VanillaStasisSaveId\s*=\s*"vanilla_stasis"' "reserved Stasis save id must be centralized."
Assert-Contains "scenario editor draft save ownership" $scenarioDraftRepository 'DraftStorageScenarioId\s*=\s*"ScenarioAuthoringDrafts"' "the editor assembly must own its private draft storage id instead of publishing it through ShelteredAPI."
Assert-NotContains "scenario runtime save guard excludes editor ids" $scenarioSaveGuards 'ScenarioAuthoringDraft' "ShelteredAPI save guards must not depend on editor-only draft storage."
Assert-Contains "scenario save guard" $scenarioSaves 'RequireCustomScenarioId\(scenarioId,\s*"ScenarioSaves\.Delete"' "DeleteScenario must reject reserved custom-scenario ids before resolving paths."
Assert-Contains "scenario save guard" $scenarioSaves 'RequireCustomScenarioId\(scenarioId,\s*"ScenarioSaves\.Overwrite"' "OverwriteScenario must reject reserved custom-scenario ids before resolving paths."
Assert-Contains "scenario save guard" $scenarioSaves 'RequireCustomScenarioId\(scenarioId,\s*"ScenarioSaves\.Get"' "GetScenario must share the centralized custom-scenario id guard."
Assert-Contains "scenario starting cast source of truth" $scenarioPlayStartReadiness "public static bool HasStartingSurvivor\(ScenarioDefinition definition\)" "scenario readiness must expose a shared authored starting-cast helper."
Assert-Contains "scenario starting cast facade" $scenarioAuthoringFacade "HasStartingSurvivor\(ScenarioDefinition definition\).*ScenarioPlayStartReadiness\.HasStartingSurvivor\(definition\)" "the public authoring facade must delegate starting-cast policy to ShelteredAPI's canonical readiness service."
Assert-Contains "scenario starting cast source of truth" $scenarioCastWorkspaceBuilder "ShelteredScenarioAuthoring\.HasStartingSurvivor\(definition\)" "cast-page empty-state guidance must consume the shared authoring facade."
Assert-Contains "scenario starting cast source of truth" $scenarioOverviewAuthoringContentBuilder "ShelteredScenarioAuthoring\.HasStartingSurvivor\(definition\)" "home checklist first-survivor status must consume the shared authoring facade."
Assert-NotContains "scenario starting cast source of truth" $scenarioOverviewAuthoringContentBuilder "HasNamedStartingSurvivor\(" "home checklist should not use stale name-based starting survivor logic."
Assert-Contains "scenario draft save resilience" $scenarioEditorController "ValidateForSave\(session\.WorkingDefinition,\s*path\).*_serializer\.Save\(session\.WorkingDefinition,\s*path\)" "draft saves must serialize after validation diagnostics instead of treating validation errors as save blockers."
Assert-NotContains "scenario draft save resilience" $scenarioEditorController "Save blocked because validation returned no result|Save blocked by scenario validation" "ScenarioEditorController.CommitChanges must not block draft serialization on content validation state."
Assert-NotContains "scenario draft save resilience" $scenarioAuthoringCommandHandlers "Scenario draft save failed validation" "the Save command must report saved-with-validation-errors instead of failed validation."
Assert-NotContains "scenario draft save resilience" $scenarioBaseModeReloadService "Base switch save failed validation|Baseline save failed validation|Restart save failed validation" "base-switch and restart save paths must not describe validation as a save failure."
Assert-NotContains "scenario draft save resilience" $scenarioAuthoringBootstrapService "Close-to-menu blocked by draft validation|Fix validation errors, then try Exit Editor" "exit-to-menu must not be blocked or described as blocked by validation after a draft is serialized."
Assert-NotContains "scenario draft save resilience" $scenarioStatusBarViewModelBuilder "Exit is blocked\\. Fix validation errors|Fix validation errors, then close the editor" "status bar copy must not imply content validation blocks draft close/save."
Assert-Contains "scenario save guard" $scenarioSaveLibrary "TryResolveStorageSaveEntry" "built-in scenario display saves must be resolvable back to their storage entry before mutation."
Assert-Contains "scenario save guard" $scenarioSaveLibrary "Delete display slot result" "built-in scenario display-slot deletes must route through resolved storage save ids."
Assert-NotContains "canonical unlimited scenario storage" $scenarioSaveLibrary 'Legacy(Surrounded|Stasis)StorageScenarioId|GetLegacyStorageScenarioId|"VanillaSurrounded"|"VanillaStasis"' "unreleased legacy scenario buckets must not be read, listed, or deleted through compatibility fallbacks."
Assert-Contains "canonical unlimited scenario storage" $scenarioSaveLibrary 'GetRegistry\(storageScenarioId\)\.ListSaves\(\)' "unlimited Surrounded and Stasis archives must list only their canonical storage registry."
Assert-Contains "standard save facade" $shelteredSaves 'public static SaveEntry\[\]\s+ListStandard\(\)' "ShelteredSaves must expose an easy built-in standard save list API."
Assert-Contains "standard save facade" $shelteredSaves 'public static SaveEntry\s+GetStandard\(string saveId\)' "ShelteredSaves must expose an easy built-in standard save get API."
Assert-Contains "standard save facade" $shelteredSaves 'public static SaveEntry\s+OverwriteStandard\(string saveId,\s*SaveOverwriteOptions options,\s*byte\[\] xmlBytes\)' "ShelteredSaves must expose an easy built-in standard save overwrite API."
Assert-Contains "standard save facade" $shelteredSaves 'public static bool\s+DeleteStandard\(string saveId\)' "ShelteredSaves must expose an easy built-in standard save delete API."
Assert-Contains "scenario save guard" $scenarioVerification 'VerifyScenarioSaveIdGuards' "scenario verification harness must exercise reserved and valid custom scenario save ids."
Assert-Contains "scenario save guard" $scenarioVerification 'DeleteScenario\(ScenarioSaveIdGuards\.StandardStorageScenarioId' "verification harness must prove DeleteScenario rejects Standard before path routing."
Assert-Contains "scenario save guard" $scenarioVerification 'OverwriteScenario\(ScenarioSaveIdGuards\.StandardStorageScenarioId' "verification harness must prove OverwriteScenario rejects Standard before path routing."
Assert-Contains "scenario save guard" $scenarioVerification 'com\.example\.scenario\.valid' "verification harness must prove a valid custom scenario id remains accepted."

Assert-Contains "scenario XML atomic save" $scenarioSerializer "BuildTempPath\(filePath\)" "scenario.xml writes must go through a same-directory temp path."
Assert-Contains "scenario XML atomic save" $scenarioSerializer "Load\(tempPath\)" "scenario.xml temp writes must be parsed before replacing the live file."
Assert-Contains "scenario XML atomic save" $scenarioSerializer "File\.Replace\(tempPath,\s*filePath,\s*backupPath,\s*false\)" "existing scenario.xml must be replaced with File.Replace and a backup."
Assert-Contains "scenario XML atomic save" $scenarioSerializer 'filePath\s*\+\s*"\.bak"' "scenario.xml replacement must retain a .bak recovery file."
Assert-Contains "scenario XML atomic verification" $scenarioVerification "VerifyAtomicScenarioWrites" "scenario verification harness must cover atomic scenario.xml replacement."
Assert-Contains "scenario XML atomic verification" $scenarioVerification "FileShare\.None" "scenario verification must simulate a failed replace and assert the original remains intact."

Assert-Contains "scenario journal contract" $scenarioDefinitionModel "public JournalDefinition Journal" "ScenarioDefinition must expose the first-class Journal section."
Assert-Contains "scenario journal contract" $scenarioJournalDefinition "class JournalEntryDefinition.*public string Id.*public string Text.*public ScenarioActorRef Writer.*public ScenarioScheduleTime DueTime.*public string TriggerId.*public string GateId.*ScenarioJournalEntryMode Mode.*Conditions" "journal entries must retain id, text, writer, timing, trigger/gate, once/repeat, and condition refs."
Assert-Contains "scenario journal XML round-trip" $scenarioSerializer "definition\.Journal\s*=\s*ReadJournal\(Child\(root,\s*""Journal""\)\)" "serializer must read the <Journal> section."
Assert-Contains "scenario journal XML round-trip" $scenarioSerializer "WriteJournal\(writer,\s*definition\.Journal\)" "serializer must write the <Journal> section."
Assert-Contains "scenario journal XML round-trip" $scenarioSerializer "ReadConditionRefs\(Child\(node,\s*""Conditions""\),\s*entry\.Conditions\).*WriteConditionRefs\(writer,\s*""Conditions"",\s*entry\.Conditions\)" "journal condition refs must round-trip through the existing gate condition machinery."
Assert-Contains "scenario journal XML round-trip" $scenarioSerializer "entry\.Writer\s*=\s*ReadJournalWriter\(node\).*WriteJournalWriter\(writer,\s*entry\.Writer\)" "journal writer actor refs must round-trip."
Assert-Contains "scenario journal XML round-trip" $scenarioSerializer "VanillaPolicy.*Suppress.*TryParseJournalCategory" "vanilla journal suppression policy must round-trip by category."
Assert-Contains "scenario journal once semantics" $scenarioJournalProvider "action\.Id\s*=\s*""journal\.""\s*\+\s*entryId.*action\.Policy\.Repeatable\s*=\s*entry\.Mode\s*==\s*ScenarioJournalEntryMode\.Repeat" "journal entries must compile into stable scheduled actions with once/repeat policy."
Assert-Contains "scenario journal once semantics" $scenarioScheduleRuntimeCoordinator "_journal\.HasExecuted\(action\.Id\)" "scheduled action runtime must preserve once execution through the runtime journal."
Assert-Contains "scenario journal effect adapter" $scheduledJournalRuntime "GetMethod\(\s*""InsertJournalEntry"".*BindingFlags\.Instance.*BindingFlags\.NonPublic.*InsertJournalEntryMethod\.Invoke" "journal writes must use the private vanilla InsertJournalEntry reflection adapter."
Assert-Contains "scenario journal effect adapter" $scheduledJournalRuntime """\[b\]""\s*\+\s*writerName.*\{writer\}.*\{day\}" "journal writes must support writer/day substitutions and writer prefix rendering."
Assert-Contains "scenario journal suppression policy" $scenarioJournalPatches "HarmonyPatch\(typeof\(JournalManager\),\s*""CreateJournalEntry""\).*ShouldSuppressCategory\(type\.ToString\(\)\)" "vanilla journal category suppression must be a CreateJournalEntry prefix."
Assert-Contains "scenario journal suppression policy" $scenarioJournalPatches "m_recordFirstEntry.*m_firstEntryEntered.*HarmonyPatch\(typeof\(JournalManager\),\s*""UpdateManager""\).*ShouldSuppressFirstEntry" "first-entry suppression must gate the vanilla first-entry fields."
Assert-Contains "scenario journal authoring UI" $scenarioAuthoringPresentationBuilder "Journal Entries" "Timeline/Events authoring must expose a Journal Entries section."
Assert-Contains "scenario journal authoring UI" ($scenarioAuthoringPresentationBuilder + $eventAuthoringCommand) "EventAuthoringCommand\.Create\(EventAuthoringOperation\.AddJournalEntry\).*ActionJournalEntryAdd" "Timeline/Events authoring must expose typed journal entry creation."
Assert-Contains "scenario journal authoring UI" ($scenarioAuthoringPresentationBuilder + $eventAuthoringCommand) "EventAuthoringCommand\.Create\(EventAuthoringOperation\.ToggleVanillaJournalCategory.*ActionJournalVanillaCategoryPrefix" "Timeline/Events authoring must expose typed vanilla policy toggles."
Assert-Contains "scenario journal timeline" $scenarioTimelineBuilder "ScenarioTimelineEntryKind\.Journal.*Journal\.Entries.*TimelineNavigationCommand\.FocusJournalEntry" "timeline must surface due-time journal entries with typed journal navigation in the journal domain."

Assert-Contains "scenario random-window policy" $scenarioSchedulePolicy "WindowEndDay.*Chance.*JitterMinutes.*MaxRuns" "scheduled actions must retain window end, chance, jitter, and max-runs policy fields."
Assert-Contains "scenario random-window policy" $scenarioSerializer "windowEndDay.*chance.*jitterMinutes.*maxRuns" "schedule policy XML must round-trip the random-window attributes additively."
Assert-Contains "scenario random-window runtime" $scenarioSchedulePolicyEvaluator "MaxRuns.*Chance.*JitterMinutes.*WindowEndDay" "schedule policy evaluator must enforce the random-window fields."
Assert-Contains "scenario random-window runtime" $scenarioScheduleRuntimeCoordinator "ScenarioExecutedActionStatus\.Skipped.*ScenarioSchedulePolicyEvaluator\.Evaluate" "schedule coordinator must use the evaluator and journal chance/window skips explicitly."
Assert-Contains "scenario random-window verification" $scenarioVerification "VerifySchedulePolicyWindows.*WindowEndDay.*Chance.*MaxRuns" "framework verification must cover window, chance, and maxRuns math."
Assert-Contains "scenario world event contract" $scenarioDefinitionModel "ScenarioVanillaSuppressionDefinition.*RandomVisitors.*Binman.*Raids.*StasisVisitors.*RadioBroadcastOdds" "scenario definitions must carry additive vanilla world-event suppression flags."
Assert-Contains "scenario world event XML" $scenarioSerializer "ReadVanillaSuppression.*WriteVanillaSuppression.*randomVisitors.*binman.*raids.*stasisVisitors.*radioBroadcastOdds" "vanilla world-event suppression flags must round-trip through XML."
Assert-Contains "scenario world event validation" $schedulingValidationRule "ScenarioEffectKind\.WorldEvent.*ValidateWorldEvent.*NpcVisit.*Raid.*Broadcast" "scheduled WorldEvent effects must validate known event types and value ranges."
Assert-Contains "scenario world event runtime" $scheduledWorldEventRuntime "NpcVisitManager.*m_pendingSpawns.*StartBreach.*Obj_Radio.*StartBroadcastingForTraders.*StartBroadcastingForRecruits" "WorldEvent runtime must bridge NPC visits, raids, and broadcast control through the researched vanilla seams."
Assert-Contains "scenario world event runtime" $scenarioServiceCollectionExtensions "ScheduledWorldEventRuntimeService.*ScenarioEffectDispatcher" "WorldEvent runtime service must be registered with the scenario effect dispatcher."
Assert-Contains "scenario world event suppression" $scenarioWorldEventRuntimeState "SuppressRandomVisitors.*SuppressBinman.*SuppressRaids.*SuppressStasisVisitors.*SuppressRadioBroadcastOdds.*IsDispatchingAuthoredRadioBroadcast" "runtime state must expose each vanilla world-event suppression category and the authored radio dispatch guard."
Assert-Contains "authored visitor priority scope" $scenarioScheduleRuntimeCoordinator 'RefreshAuthoredVisitorPriority.*EvaluateSchedule.*ScenarioSchedulePolicyDecision\.Due.*IsGateSatisfied.*AreConditionsSatisfied.*SetAuthoredVisitorPriority' "only due, ready, pending authored actions may claim transient visitor priority."
Assert-Contains "authored visitor classification" $scenarioScheduleRuntimeCoordinator 'ContainsAuthoredVisitorEffect.*ScenarioEffectKind\.WorldEvent.*eventType.*NpcVisit' "transient visitor priority must classify only authored NpcVisit world-event effects."
Assert-Contains "authored visitor priority seam" $scenarioWorldEventRuntimeState '_authoredVisitorPriority.*SuppressRandomVisitors.*SetAuthoredVisitorPriority' "transient authored visitor priority must reuse the narrow random-visitor suppression seam."
Assert-Contains "scenario world event suppression" $scenarioWorldEventPatches "UpdateSurvivial.*UpdateStasis.*UpdateBinManSpawn.*UpdateManager.*StartBroadcastingForTraders.*StartBroadcastingForRecruits" "Harmony suppression must patch visitor, binman, breach, and radio broadcast seams."
Assert-Contains "scenario world event timeline" $scenarioTimelineBuilder "ScenarioEffectKind\.WorldEvent.*World event" "timeline must label scheduled WorldEvent actions generically."
Assert-Contains "scenario world event timeline" $scenarioPublishAuthoringContentBuilder "BuildWorldEventLabel.*world_event.*WEV" "publish timeline chips must give WorldEvent actions a distinct domain and glyph."
Assert-Contains "station upgrade property contract" $scenarioStationUpgradeService "UpgradePropertyPrefix\s*=\s*""upgrade\.""[\s\S]*StatPropertyPrefix\s*=\s*""stat\.""" "Station tiers must keep the ObjectPlacement CustomProperties contract shape."
Assert-Contains "station upgrade runtime apply" $scenarioBunkerApplyService "ScenarioObjectStatePropertyService\.Apply\(spawned,\s*placement\).*ScenarioStationUpgradePropertyService\.Apply\(spawned,\s*placement,\s*result\)" "Bunker object apply must route authored station level, upgrade paths, and stat overrides through the station applicator."
Assert-NotContains "initial shelter object capture" $scenarioAuthoringCaptureService "obj\.initialObject" "Initial-layout shelter objects must be eligible for individual and full-world capture."
Assert-Contains "captured object identity assignment" $scenarioAuthoringCaptureService "AssignMissingObjectIdentities\(session\).*_identityAssignmentService\.AssignMissingIds\(session\)" "Shelter-object capture must assign scenario ids and runtime binding keys immediately."
Assert-Contains "implicit station placement identity" $scenarioAuthoringCommandHandlers "edits\.ObjectPlacements\.Add\(placement\).*_identityAssignmentService\.AssignMissingIds\(session\)" "Editing an uncaptured station must assign its placement identity immediately."
Assert-Contains "adopted object state replay" $scenarioBunkerApplyService "FindExistingWorldObject\(manager,\s*placement\).*ScenarioObjectStatePropertyService\.Apply\(persisted,\s*placement\).*ScenarioStationUpgradePropertyService\.Apply\(persisted,\s*placement,\s*result\).*ScenarioObjectStartStateApplyService\.ApplyToObject\(persisted,\s*placement,\s*result\).*ShouldMaterializeAtStart\(placement\)" "Existing base or persisted objects must be adopted and receive state, upgrade, and RemovedAtStart handling before spawn eligibility is considered."
Assert-NotContains "optional object support warnings" $scenarioAuthoringPresentationBuilder "Missing foundation or expansion support" "Objects without optional foundation or expansion dependencies must not be presented as invalid."
Assert-Contains "explicit foundation warning" $scenarioAuthoringPresentationBuilder "!string\.IsNullOrEmpty\(objectPlacement\.RequiredFoundationId\)\s*&&\s*!HasFoundation" "Only an explicit unresolved foundation reference should produce an inspector warning."
Assert-Contains "explicit expansion warning" $scenarioAuthoringPresentationBuilder "!string\.IsNullOrEmpty\(objectPlacement\.RequiredBunkerExpansionId\)\s*&&\s*!HasExpansion" "Only an explicit unresolved expansion reference should produce an inspector warning."
Assert-NotContains "irrelevant per-object scenario rules" $scenarioAuthoringPresentationBuilder 'BuildScenarioBehaviorSection|Title = "Scenario Rules"|Property\("Timeline Links"' "The object inspector must not render the unrelated always-present Scenario Rules and Timeline Links section."
Assert-Contains "bunker entrance root promotion" $scenarioWorldObjectDisplayNames 'ResolveLogicalRoot.*IsShelterEntrance' "Bunker entrance implementation children such as mesh_mask must promote to the entrance logical root."
Assert-Contains "bunker entrance display alias" $scenarioWorldObjectDisplayNames '"Bunker Entrance".*"entrance".*"shelter_grid"' "The shelter_grid entrance target must use the Bunker Entrance display alias."
Assert-Contains "bunker entrance shared display resolver" ($scenarioAuthoringSelectionService + $scenarioHierarchyContentBuilder) 'ScenarioWorldObjectDisplayNameResolver\.Resolve' "Selection and hierarchy rows must share the world-object display-name resolver."
Assert-Contains "station upgrade capture" $scenarioBunkerDraftService "previewHost\.CaptureRuntimeObjectState\(obj,\s*placement\).*previewHost\.CaptureStationUpgradeState\(obj,\s*placement\)" "Editor capture must route neutral object state and station-specific state through the injected owned preview session."
Assert-Contains "station upgrade preview session" $scenarioPreviewSession "CaptureStationUpgradeState.*ScenarioStationUpgradePropertyService\.Capture.*GetStationUpgradeSnapshot.*ScenarioStationUpgradePropertyService\.BuildSnapshot.*TryChangeStationUpgradeLevel.*ScenarioStationUpgradePropertyService\.TrySetUpgradeLevel" "the preview session must delegate station authoring operations to one canonical ShelteredAPI service."
Assert-Contains "station upgrade host" $scenarioPreviewSessionHost "GetStationUpgradeSnapshot.*_current\.GetStationUpgradeSnapshot.*TryChangeStationUpgradeLevel.*_current\.TryChangeStationUpgradeLevel" "the editor host must use its owned preview session for station queries and mutations."
Assert-NotContains "station upgrade static facade" $scenarioRuntimeFacade "public static (?:bool|void|ScenarioStationUpgradeSnapshot) (?:IsStationObject|CaptureStationUpgradeState|GetStationUpgradeSnapshot|TryChangeStation)" "Editor-only station operations must not regain fine-grained static runtime wrappers."
Assert-Contains "station upgrade safe stats" $scenarioStationUpgradeService "StatFuelCapacity.*StatPowerOutput.*StatOutputRate.*StatWaterCapacity.*StatWaterGeneration.*StatOxygenMultiplier" "Station stat overrides must stay limited to verified post-apply reads."
Assert-Contains "station upgrade water capacity registration" $scenarioStationUpgradeService "UnRegisterStorage\(tank\).*SetField\(tank,\s*WaterTankCapacityField,\s*capacity\).*RegisterStorage\(tank\)" "Water tank capacity overrides must update WaterManager registration idempotently."
Assert-Contains "station upgrade editor UI" ($scenarioAuthoringPresentationBuilder + $stationUpgradeCommand) "(?=.*BuildStationUpgradeSection)(?=.*StationUpgradeCommand\.ChangeObjectLevel)(?=.*StationUpgradeCommand\.ChangeUpgradeLevel)(?=.*BuildStationAdvancedSection)(?=.*StationUpgradeCommand\.ChangeStat)" "World inspector must expose typed station level/path steppers and advanced stat override controls."
Assert-Contains "station upgrade commands" $scenarioAuthoringCommandHandlers "StationUpgradeCommandHandler.*_previewHost\.TryChangeStationObjectLevel.*_previewHost\.TryChangeStationUpgradeLevel.*_previewHost\.TryChangeStationStat" "Station editor controls must mutate placement CustomProperties and the selected live object through the owned preview session."
Assert-Contains "animation preview lifecycle" $scenarioPreviewSession "TryPreviewRuntimeSpriteFrame.*TrackAnimationPreview.*TryPlayRuntimeSpriteAnimation.*TrackAnimationPreview.*Dispose\(\).*StopRuntimeSpriteAnimation" "Animation previews must be owned and restored by the disposable preview session."
Assert-NotContains "animation preview static facade" $scenarioRuntimeFacade "public static (?:bool|void) (?:TryPreviewRuntimeSpriteFrame|TryPlayRuntimeSpriteAnimation|StopRuntimeSpriteAnimation)" "Editor-only animation preview operations must not regain fine-grained static runtime wrappers."
Assert-Contains "station XML property round-trip" $scenarioSerializer "ReadProperties\(Child\(placementElement,\s*""CustomProperties""\),\s*placement\.CustomProperties\).*WriteProperties\(writer,\s*""CustomProperties"",\s*placement\.CustomProperties\)" "ObjectPlacement CustomProperties must continue to persist station level, upgrade.*, and stat.* overrides."

Assert-Contains "foreground-free placement" ($assetPlacementCommands + $scenarioBuildPlacement) "ActionBuildPlacementCommitGridPrefix.*BuildPlacementCommandKind\.CommitGrid.*CommitPlacementAtGridCell.*ShelteredScenarioRuntime\.GetShelterGridCellCenter.*CompleteRoomPlacement.*CompleteObjectPlacement.*TryCompletePlacement" "semantic placement must commit an armed asset-browser placement at an explicit grid cell through the normal validation and draft-recording path."
Assert-Contains "build palette selection details" $scenarioBuildPlacement "model\.DefinitionReference = _activePlacement\.DefinitionReference.*model\.ObjectKind.*model\.ObjectLevel.*model\.PlacementSurface.*model\.Footprint = BuildActiveFootprint" "selecting a workbench or shelter-system palette card must publish its object-specific placement facts."
Assert-Contains "build palette details page" $scenarioAuthoringPresentationBuilder 'BuildPlacementStatusSection.*Property\("Type", model\.ObjectKind\).*Property\("Level", model\.ObjectLevel\.Value\.ToString\(\)\).*Property\("Definition", model\.DefinitionReference\).*Property\("Footprint", model\.Footprint\)' "the Build Palette details pane must render the selected object's type, level, definition, and footprint."

Assert-Contains "scenario conversation contract" $scenarioDefinitionModel "ScenarioConversationAuthoringDefinition.*ScenarioConversationSuppressionDefinition.*SuppressVanillaRandomChatter.*SuppressedVanillaCategories.*SuppressedVanillaTopicKeys" "ScenarioDefinition must expose authored conversations and vanilla chatter suppression settings."
Assert-Contains "scenario conversation contract" $scenarioDefinitionModel "ScenarioConversationDefinition.*ScenarioConversationTriggerDefinition.*ScenarioConversationParticipantDefinition.*ScenarioConversationLineDefinition" "conversation definitions must include trigger, participants, conditions, lines, and tags."
Assert-Contains "scenario conversation XML round-trip" $scenarioSerializer "definition\.Conversations\s*=\s*ReadConversations\(Child\(root,\s*""Conversations""\)\).*WriteConversations\(writer,\s*definition\.Conversations\)" "serializer must read and write the <Conversations> section."
Assert-Contains "scenario conversation XML round-trip" $scenarioSerializer "ReadConversationParticipants.*ReadConversationLines.*WriteConversationParticipants.*WriteConversationLines" "conversation participants and lines must round-trip through XML."
Assert-Contains "scenario conversation effect" $scenarioEffectKind "StartConversation" "ScenarioEffectKind must include StartConversation."
Assert-Contains "scenario conversation effect" $scenarioEffectDefinitionModel "public string ConversationId" "effects must carry a conversationId for StartConversation."
Assert-Contains "scenario conversation runtime" $scenarioConversationRuntime "ScenarioEffectKind\.StartConversation.*FamilyMember.*Say\(ResolveText\(line\)\).*isInCoversation" "runtime must dispatch StartConversation into FamilyMember speech bubbles and conversation flags."
Assert-Contains "scenario conversation diagnostic" $scenarioConversationRuntime "(?=.*unresolvedRequired)(?=.*resolverObservations)(?=.*DescribeFamilyResolutionState)(?=.*RetryPending)" "participant resolution failures must identify unresolved slots, report observed runtime state, and record a retry diagnostic."
Assert-Contains "scenario conversation retry classification" $scenarioConversationRuntime "IScenarioRetryableEffectHandler.*retryable = true.*RecordParticipantResolutionFailure" "participant resolution failures must be explicitly classified as retryable."
Assert-Contains "scenario conversation retry consumption" $scenarioScheduleRuntimeCoordinator "ShouldJournalEffectFailure\(retryableFailure\).*return !retryableFailure.*ShouldLogRetryableFailure" "retryable effect failures must remain out of the execution journal and throttle warnings."
Assert-Contains "scenario once-only skip diagnostic" $scenarioScheduleRuntimeCoordinator "_onceConsumptionLogged\.Add\(action\.Id\).*MMLog\.WriteDebug" "the in-memory once-only skip path must emit one debug diagnostic."
Assert-Contains "scenario conversation random pool" $scenarioConversationRuntime "TryHandleRandomComment.*Weight.*Once.*CooldownDays" "runtime must select random-pool conversations by weight and cooldown/once policy."
Assert-Contains "scenario conversation suppression" $scenarioConversationRuntime "SuppressVanillaRandomChatter.*SuppressedVanillaTopicKeys.*SuppressedVanillaCategories" "runtime must enforce whole/category suppression and retain topic-key policy."
Assert-Contains "scenario conversation suppression" $scenarioConversationPatches "HarmonyPatch\(typeof\(FamilyMember\),\s*""SayRandomComment""\).*TryHandleRandomComment" "random conversation injection must patch FamilyMember.SayRandomComment."
Assert-Contains "scenario conversation suppression" $scenarioConversationPatches "SayRandomCommentPrefix.*TryHandleRandomComment.*__result\s*=\s*string\.Empty" "authored conversations must consume the vanilla idle slot without returning runtime status text as a speech bubble."
Assert-Contains "scenario conversation suppression" $scenarioConversationPatches "GetRandomBantzSpeech.*ShouldSuppressGenericBantz.*GetRandomIllnessSpeech.*ShouldSuppressIllness" "vanilla category suppression must patch generic bantz and illness speech groups."
Assert-Contains "scenario conversation scheduling" $scenarioConversationProvider "ScenarioConversationTriggerSource\.Event.*ScenarioConversationTriggerSource\.Timeline.*ScenarioEffectKind\.StartConversation" "event/timeline conversations must compile to StartConversation scheduled actions."
Assert-Contains "scenario conversation registration" $scenarioServiceCollectionExtensions "ScenarioConversationRuntimeService.*dispatcher\.Register\(resolver\.Get<ScenarioConversationRuntimeService>\(\)\).*ScenarioConversationScheduledActionProvider" "conversation runtime and schedule provider must be registered."
Assert-Contains "scenario conversation validation" $scenarioConversationValidation "dangling|missing story character|empty line|speaker slot|SuppressedVanillaTopicKeys" "validation must flag participant/line issues and document topic-key suppression limits."
Assert-Contains "scenario conversation UI" $scenarioQuestAuthoringContentBuilder "AppendConversationSections.*Suppress Vanilla Random.*Run Preview.*ScenarioCastMemberPickerBuilder\.BuildSection" "Story workshop must expose conversations, suppression settings, actor picking, and preview."
Assert-Contains "conversation speaker typed payload" $scenarioQuestAuthoringContentBuilder 'StoryAuthoringCommands\.SetConversationLineSpeaker\(conversationIndex, lineIndex, slot\)' "line-speaker actions must carry the selected slot in the typed Story command payload."
Assert-NotContains "conversation speaker typed payload" $scenarioQuestAuthoringContentBuilder 'ActionStoryConversationLineSpeakerPrefix|Uri\.EscapeDataString\(slot\)' "line-speaker actions must not rebuild or parse a string action-id transport."

Assert-Contains "scenario actor contract" $scenarioDefinitionModel "public sealed class ScenarioActorRef.*public string Kind.*public int LocalId.*public string Domain.*public string BindingType.*public string BindingKey.*public string DisplayNameFallback.*public string RequiredModId" "ScenarioActorRef must retain the minimal actor identity and binding contract."
Assert-Contains "scenario actor contract" $scenarioDefinitionModel "public sealed class ScenarioActorComponentDefinition.*public string ComponentId.*public string OwnerModId.*public int Version.*public string PayloadJson" "ScenarioActorComponentDefinition must preserve owner/version/payload for unknown component round-trips."
Assert-Contains "scenario actor attachment" $scenarioDefinitionModel "class ScenarioNpcDefinition.*ActorComponents = new List<ScenarioActorComponentDefinition>.*public ScenarioActorRef ActorRef.*public List<ScenarioActorComponentDefinition> ActorComponents" "Scenario NPCs must carry actor refs and component payloads."
Assert-Contains "scenario actor attachment" $scenarioDefinitionModel "class FamilyMemberConfig.*ActorComponents = new List<ScenarioActorComponentDefinition>.*public ScenarioActorRef ActorRef.*public List<ScenarioActorComponentDefinition> ActorComponents" "Starting family configs must carry actor refs and component payloads."
Assert-Contains "scenario actor attachment" $scenarioDefinitionModel "class FutureSurvivorDefinition.*ActorComponents = new List<ScenarioActorComponentDefinition>.*public ScenarioActorRef ActorRef.*public List<ScenarioActorComponentDefinition> ActorComponents" "Future survivors must carry actor refs and component payloads."
Assert-Contains "scenario actor attachment" $scenarioConditionRefModel "public ScenarioActorRef ActorRef" "Scenario conditions must carry actor refs for actor-bound gates."
Assert-Contains "scenario actor attachment" $scenarioEffectDefinitionModel "public ScenarioActorRef ActorRef" "Scenario effects must carry actor refs for actor-bound effects."
Assert-Contains "actor-ref XML round-trip" $scenarioActorXmlSerializer "ReadActorRef\(XmlElement parent\).*ScenarioXmlSerializerUtil\.Child\(parent,\s*""Actor""\).*actorRef\.Kind.*actorRef\.LocalId.*actorRef\.BindingType.*actorRef\.BindingKey" "Actor refs must deserialize from the <Actor> XML shape."
Assert-Contains "actor-ref XML round-trip" $scenarioActorXmlSerializer "WriteActorRef\(XmlWriter writer,\s*ScenarioActorRef actorRef\).*WriteStartElement\(""Actor""\).*""kind"".*""localId"".*""bindingType"".*""bindingKey""" "Actor refs must serialize to the <Actor> XML shape."
Assert-Contains "actor component XML preservation" $scenarioActorXmlSerializer "ReadActorComponents\(.*""ActorComponents"".*""Component"".*component\.ComponentId.*component\.OwnerModId.*component\.Version.*component\.PayloadJson" "Actor component envelopes must deserialize owner/version/payload."
Assert-Contains "actor component XML preservation" $scenarioActorXmlSerializer "WriteActorComponents\(.*WriteStartElement\(""ActorComponents""\).*WriteStartElement\(""Component""\).*""ownerModId"".*""version"".*""PayloadJson""" "Actor component envelopes must serialize unknown payload JSON for round-trip preservation."
Assert-Contains "actor-ref family XML" $familyScenarioSerializer "ReadFamilyMember\(memberElement, true\).*survivor\.ActorRef = ScenarioActorXmlSerializer\.ReadActorRef\(futureElement\).*ReadActorComponents\(futureElement,\s*survivor\.ActorComponents\).*ReadFamilyMember\(nestedMember \?\? survivorElement, false\)" "Future actor identity must be read only from FutureSurvivor while starting-member identity remains on Member."
Assert-Contains "actor-ref family XML" $familyScenarioSerializer "WriteFamilyMember\(writer,\s*""Member"",\s*value\.Members\[i\], true\).*WriteActorRef\(writer,\s*survivor\.ActorRef\).*WriteActorComponents\(writer,\s*survivor\.ActorComponents\).*WriteFamilyMember\(writer,\s*""Survivor"",\s*survivor\.Survivor, false\)" "Future actor identity must serialize only on FutureSurvivor while starting-member identity remains on Member."
Assert-Contains "survivor condition contract" $scenarioDefinitionModel "class FamilyMemberConfig.*Conditions = new FamilyMemberConditionConfig\(\).*public FamilyMemberConditionConfig Conditions" "Starting and future survivor configs must retain authored starting condition overrides."
Assert-Contains "survivor condition contract" $scenarioDefinitionModel "class FamilyMemberConditionConfig.*public int\? Hunger.*public int\? Thirst.*public int\? Fatigue.*public int\? Dirtiness.*public int\? Toilet.*public int\? Stress" "Authored survivor conditions must cover the runtime BehaviourStat fields that can be safely applied."
Assert-Contains "survivor condition XML" $familyScenarioSerializer "ReadFamilyConditions\(ScenarioXmlSerializerUtil\.Child\(memberElement,\s*""Condition""\)\).*ReadFamilyConditions\(XmlElement element\).*""hunger"".*""thirst"".*""fatigue"".*""dirtiness"".*""toilet"".*""stress""" "Family XML must deserialize starting condition overrides from the dedicated Condition element."
Assert-Contains "survivor condition XML" $familyScenarioSerializer "WriteFamilyConditions\(.*WriteStartElement\(""Condition""\).*""hunger"".*""thirst"".*""fatigue"".*""dirtiness"".*""toilet"".*""stress""" "Family XML must serialize starting condition overrides for round-trip persistence."
Assert-Contains "survivor stat authoring" $scenarioFamilyMemberFactory "public const int StatMin = 1.*public const int StatMax = 20.*ClampStat" "Survivor stat editing must use the vanilla family authoring range of 1-20."
Assert-Contains "survivor stat authoring" $scenarioCharacterEditorAuthoringService "CharacterEditorCommandKind\.SetStat.*ScenarioFamilyConfigurationPolicy\.ClampStat" "Survivor stat rows must support direct numeric entry through the editor-owned family policy."
Assert-Contains "survivor trait picker" $scenarioAuthoringContracts "class ScenarioSurvivorTraitRowViewModel.*PickerKey.*PreviousAction.*NextAction.*PickerAction.*Options" "Survivor trait rows must expose picker metadata plus previous/next actions."
Assert-Contains "survivor trait picker" $scenarioSurvivorWorkspaceDocumentBuilder "BuildTraitOptions\(.*ScenarioSurvivorTraitConflictRules\.ConflictsWithSelection.*GetTraitDescription" "Survivor trait picker options must include effect descriptions and block paired vanilla conflicts through the shared rule source."
Assert-Contains "survivor condition runtime" $scenarioFamilyMemberFactory "ApplyConditions\(FamilyMember member,\s*FamilyMemberConfig config\).*member\.stats\.hunger.*member\.stats\.thirst.*member\.stats\.fatigue.*member\.stats\.dirtiness.*member\.stats\.toilet.*member\.stats\.stress" "Runtime survivor materialization must apply authored BehaviourStat condition values."
Assert-Contains "survivor condition runtime" $familyApplyService "ScenarioFamilyMemberFactory\.ApplyConditions\(member,\s*config\)" "Existing-family apply must route authored condition values through the shared runtime helper."
Assert-Contains "survivor condition runtime" $scenarioFutureSurvivorRecruitBindingService "ScenarioFamilyMemberFactory\.ApplyConditions\(member,\s*pending\.Survivor != null \? pending\.Survivor\.Survivor : null\)" "Accepted ask-to-join recruits must receive authored starting condition values."
Assert-Contains "survivor condition editor UI" $scenarioSurvivorWorkspaceDocumentBuilder "BuildSurvivorConditionRows\(.*ConditionIds.*CharacterEditorCommandKind\.SetCondition" "Focused survivor editor view models must expose editable starting condition rows."
Assert-Contains "survivor condition editor UI" $scenarioAuthoringWindowRenderer "DrawSurvivorConditionRow.*DrawSurvivorInlineTextField.*DrawSurvivorTraitPickerPopup" "Focused survivor editor renderer must draw condition direct-entry fields and the trait picker popup."
Assert-Contains "survivor randomize declared scope" $scenarioSurvivorAuthoringOperations 'RandomizeDisclosure = "Randomizes: name, gender, age, appearance, stats, traits\. Keeps: story links, arrival settings, starting condition, skills, actor identity\."' "Randomize must tell creators exactly what changes and what remains linked."
Assert-Contains "survivor randomize declared scope" $scenarioSurvivorAuthoringOperations "RandomizeDeclaredFields\(FamilyMemberConfig member\)(?:(?!member\.Conditions|member\.Skills|member\.ActorRef).)*member\.Gender.*member\.ExactAge.*member\.Name.*member\.Stats.*member\.Traits.*RandomizeAppearance\(member\)" "Randomize must touch only name, gender, age, appearance, stats, and traits, preserving condition, skills, and actor identity."
Assert-Contains "survivor bulk action undo" $scenarioCharacterEditorAuthoringService 'RecordFamilyUndo\(session, "Randomize survivor"\).*RandomizeDeclaredFields' "Randomize must record a family history snapshot before mutation."
Assert-Contains "appearance random texture bounds" $scenarioEditorCharacterAppearanceService "RandomTextureId.*GetTextureList\(meshType, part\).*UnityEngine\.Random\.Range\(0, textures\.Count\).*IsCustomizationTexture" "Random Look must choose from the actual per-part texture list instead of vanilla cross-array assumptions."
Assert-Contains "appearance random color bounds" $scenarioEditorCharacterAppearanceService "RandomColorHex.*GetVanillaColorList\(part\).*UnityEngine\.Random\.Range\(0, colors\.Count\)" "Random Look must index the actual per-color option list."
Assert-Contains "appearance display/runtime parity" $scenarioCharacterAppearanceService "ResolveConfiguredColors.*DefaultHairColor.*DefaultSkinColor.*DefaultShirtColor.*DefaultPantsColor.*HairColorHex.*SkinColorHex.*ShirtColorHex.*PantsColorHex" "The editor and runtime must resolve authored or fallback survivor colors through one shared policy."
Assert-Contains "appearance display/runtime parity" $scenarioFamilyMemberFactory "ResolveConfiguredColors\(\s*appearance,\s*out attributes\.m_hairColor,\s*out attributes\.m_skinColor,\s*out attributes\.m_shirtColor,\s*out attributes\.m_pantsColor" "Spawn attributes must use the same survivor colors displayed by the editor, including defaults."
Assert-Contains "survivor bulk action undo" $scenarioCharacterEditorAuthoringService 'RecordFamilyUndo\(session, "Duplicate starting survivor"\).*DuplicateMember' "Duplicate must record a family history snapshot before mutation."
Assert-Contains "survivor duplicate fresh actor" $scenarioSurvivorAuthoringOperations "DuplicateMember\(FamilyMemberConfig source\).*copy\.ActorRef = null.*DuplicateFutureSurvivor.*copy\.ActorRef = null" "Duplicate must never retain the source member or future-survivor actor reference."
Assert-Contains "survivor duplicate fresh actor" $scenarioCharacterEditorAuthoringService "DuplicateFutureSurvivor\(survivor, survivors\).*EnsureFutureSurvivorRef\(session\.WorkingDefinition, duplicate, duplicateIndex\).*DuplicateMember\(config\).*EnsureStartingMemberRef\(session\.WorkingDefinition, duplicate, duplicateIndex\)" "Every duplicate must receive a newly resolved future or starting actor identity."
Assert-Contains "survivor skills honesty" ($scenarioSurvivorWorkspaceDocumentBuilder + $scenarioAuthoringWindowRenderer) "Skills can't be authored yet - the game doesn't expose a stable way to save them\. Strengths and weaknesses below DO work\..*SkillsLimitationText" "The stats panel must plainly disclose that skill authoring is intentionally unavailable."
Assert-Contains "survivor trait conflict source" $scenarioSurvivorTraitConflictRules "public static class ScenarioSurvivorTraitConflictRules.*ConflictsWithSelection.*HasConflict" "Trait conflicts must remain one shared ShelteredAPI policy consumed by runtime validation and the separately compiled editor."
Assert-Contains "survivor trait picker validator agreement" $scenarioSurvivorWorkspaceDocumentBuilder "ScenarioSurvivorTraitConflictRules\.ConflictsWithSelection" "The trait picker must consume the shared conflict policy."
Assert-Contains "survivor trait picker validator agreement" $scenarioValidator "ScenarioSurvivorTraitConflictRules\.HasConflict" "Validation must consume the same conflict policy as the picker."
Assert-Contains "actor-ref scenario XML" $scenarioSerializer "character\.ActorRef = ScenarioActorXmlSerializer\.ReadActorRef\(node\).*ReadActorComponents\(node,\s*character\.ActorComponents\).*condition\.ActorRef = ScenarioActorXmlSerializer\.ReadActorRef\(node\).*effect\.ActorRef = ScenarioActorXmlSerializer\.ReadActorRef\(node\)" "Scenario serializer must read actor refs for NPCs, conditions, and effects."
Assert-Contains "actor-ref scenario XML" $scenarioSerializer "WriteActorRef\(writer,\s*character\.ActorRef\).*WriteActorComponents\(writer,\s*character\.ActorComponents\).*WriteActorRef\(writer,\s*condition\.ActorRef\).*WriteActorRef\(writer,\s*effect\.ActorRef\)" "Scenario serializer must write actor refs for NPCs, conditions, and effects."
Assert-Contains "legacy actor load" $scenarioActorXmlSerializer "if \(element == null\)\s*return null" "Legacy XML without <Actor> must load without synthesizing serialized refs."
Assert-Contains "deterministic synthetic actor identity" $scenarioActorResolver "BuildStartingMemberRef\(.*DeterministicLocalId\(domain \+ ""\|member\|"" \+ Math\.Max\(0,\s*memberIndex\)\.ToString\(\)\)" "Starting survivor IDs must be deterministic from scenario id and member index."
Assert-Contains "deterministic synthetic actor identity" $scenarioActorResolver "BuildFutureSurvivorRef\(.*DeterministicLocalId\(domain \+ ""\|future\|"" \+ id\)" "Future survivor IDs must be deterministic from scenario id and FutureSurvivorDefinition.Id."
Assert-Contains "deterministic synthetic actor identity" $scenarioActorResolver "baseId.*survivor\.Id = baseId.*survivor\.Id = baseId \+ ""_"" \+ \(collisionSuffix\+\+\)\.ToString\(\).*BuildFutureSurvivorRef" "Future-survivor collision resolution must persist the same id used to build actor identity."
Assert-Contains "deterministic synthetic actor identity" $scenarioActorResolver "uint hash = 2166136261u.*hash \*= 16777619u" "Scenario actor IDs must use a stable hash, not string.GetHashCode."
Assert-NotContains "deterministic synthetic actor identity" $scenarioActorResolver "GetHashCode\(" "Scenario actor IDs must not use process-randomized string.GetHashCode."
Assert-Contains "scenario actor resolver ladder" $scenarioActorResolver "TryBuildActorId\(actorRef,\s*out requestedId\).*_actors\.TryGet\(requestedId,\s*out exact\).*_actors\.TryResolve\(actorRef\.BindingType,\s*actorRef\.BindingKey,\s*out boundId\).*_actors\.Ensure\(new ActorCreateRequest" "Resolver must try exact ActorId, then ActorBinding, then scenario-owned synthetic Ensure."
Assert-Contains "scenario actor resolver behavior" $scenarioActorResolver "IsScenarioOwnedSynthetic\(definition,\s*actorRef,\s*requestedId\).*ActorPresenceState\.Offscreen.*ActorFlags\.Persistent \| ActorFlags\.Synthetic" "Resolver synthetic fallback must be scenario-owned, persistent, synthetic, and offscreen."
Assert-Contains "scenario actor resolver behavior" $scenarioActorResolver "BuildProfile\(actorRef,\s*familyMember,\s*npc\).*BuildAttributes\(familyMember,\s*npc\).*HydrateSerializedComponents\(actorId,\s*components\)" "Resolver must centralize built-in profile/attribute and registered component hydration."
Assert-Contains "scenario actor resolver behavior" $scenarioActorResolver "GetDisplayName\(ActorId actorId,\s*string fallback\).*TryGet<ActorProfileComponent>" "Resolver must centralize display/profile lookup."
Assert-NotContains "canonical family-member binding" $scenarioActorResolver 'legacyFamilyBinding|BindingType, "FamilyMember"|actorRef\.BindingKey, candidate\.firstName|actorRef\.BindingKey, fullName' "Scenario actor resolution must not retain the unreleased FamilyMember name-binding fallback."
Assert-NotContains "canonical future-survivor actor owner" ($scenarioActorResolver + $scheduledSurvivorRuntimeService + $scenarioCastMemberReferenceCatalog + $scenarioTimelineBuilder) 'Survivor\.Survivor\.ActorRef|survivor\.Survivor\.ActorRef|future\.Survivor\.ActorRef' "Future-survivor consumers must use only FutureSurvivorDefinition.ActorRef."
Assert-Contains "authored schedule naming" $schedulingValidationRule 'ValidateAuthoredSchedules.*authored:survivor:.*authored:inventory:.*authored:weather:' "Authored schedule validation keys must not carry legacy naming."
Assert-NotContains "authored schedule naming" $schedulingValidationRule 'ValidateLegacySchedules|legacy:(survivor|inventory|weather)' "Scenario schedule validation must not retain unreleased legacy keys."
Assert-Contains "authored timeline naming" $scenarioTimelineBuilder 'authored\.survivor\..*authored\.inventory\..*authored\.weather\..*authored\.quest\..*authored\.bunker\.expansion\..*runtimeState, "authored"' "Authored timeline rows must use canonical ids and source labels."
Assert-NotContains "authored timeline naming" $scenarioTimelineBuilder 'legacy\.(survivor|inventory|weather|quest|bunker)|runtimeState, "legacy"' "Timeline IDs and source labels must not retain unreleased legacy naming."
Assert-Contains "scenario actor apply hook" $scenarioApplyCoordinator "ApplyStep\(""actors"",\s*result,\s*delegate \{ _actorResolver\.EnsureScenarioActors\(definition\); \}\)" "Runtime apply must minimally ensure actor-backed cast records before legacy materialization."
Assert-Contains "scenario cast actor authoring" $scenarioCharacterEditorAuthoringService "EnsureStartingMemberRef\(session\.WorkingDefinition,\s*config,\s*family\.Members\.Count\)" "New starting survivors must receive a scenario-owned synthetic actor ref at creation time."
Assert-Contains "scenario cast actor authoring" $scenarioGameplayScheduleAuthoringService "EnsureFutureSurvivorRef\(session\.WorkingDefinition,\s*survivor,\s*family\.FutureSurvivors\.Count\)" "New future survivors must receive a scenario-owned synthetic actor ref at creation time."
Assert-Contains "scenario cast actor save" $scenarioEditorController "AssignMissingCastActorRefs\(session\.WorkingDefinition\).*_serializer\.Save\(session\.WorkingDefinition,\s*path\)" "Editor save must assign missing cast actor refs before writing scenario XML."
Assert-Contains "scenario cast live identity capture" $scenarioCastWorkspaceViewModelBuilder "CharacterEditorCommand\.AddLiveStarting\(actorLocalId\)" "Live-world add-to-cast actions must target FamilyMember actor identity instead of live list index."
Assert-Contains "scenario cast live identity capture" $scenarioAuthoringCaptureService "CreateLiveFamilyMemberRef\(member\).*FindFamilyByActorRef" "Family capture must persist and diff live survivors by actor identity before legacy name matching."
Assert-Contains "scenario family materialization binding" $familyApplyService "ResolveAuthoredMember\(definition,\s*config,\s*i,\s*members\).*TryResolveFamilyMember\(definition,\s*config\.ActorRef" "Family apply must resolve authored members by actor ref before legacy index fallback."
Assert-Contains "scenario family materialization binding" $familyApplyService "BindMaterializedMember\(definition,\s*config\.ActorRef,\s*member,\s*result\)" "Family apply must bind materialized starting members after FamilyMember.GetId is available."
Assert-Contains "scenario survivor actor runtime" $scheduledSurvivorRuntimeService "FindFutureSurvivor\(definition,\s*effect\).*ReferencesSameActor" "Future survivor effects must resolve actor refs before legacy survivor string IDs."
Assert-Contains "scenario survivor actor runtime" $scheduledSurvivorRuntimeService "condition\.ActorRef.*TryResolveFamilyMember\(definition,\s*condition\.ActorRef.*FindPresentSurvivorByName" "Survivor conditions must resolve actor refs first while retaining legacy first-name fallback."
Assert-Contains "scenario actor editor catalog" $scenarioCastMemberReferenceCatalog "Build\(ScenarioDefinition definition,\s*bool includeStarting,\s*bool includeFuture\).*family\.Members.*family\.FutureSurvivors" "G5 editor actor picker catalog must include both starting and future survivors."
Assert-Contains "scenario actor editor picker" $scenarioCastMemberPickerBuilder "ScenarioAuthoringInspectorSectionLayout\.CastCardGrid.*CompactReference\s*=\s*true.*ScenarioCastPortraitResolver" "G5 cast-member picker must reuse compact cast cards with portraits."
Assert-Contains "scenario actor editor picker" $scenarioAuthoringPresentationBuilder "ScenarioCastMemberPickerBuilder\.BuildSection.*EventAuthoringOperation\.SetGateConditionActor.*ScenarioCastMemberPickerBuilder\.BuildSection.*EventAuthoringOperation\.SetScheduledEffectActor" "Focused event editors must expose typed actor picker sections for survivor conditions and spawn effects."
Assert-Contains "scenario actor editor storage" $scenarioEventAuthoringService "ApplyConditionActorTarget.*condition\.ActorRef\s*=\s*ScenarioCastMemberReferenceCatalog\.CopyActorRef.*condition\.TargetId\s*=\s*candidate\.TargetId" "Picking a survivor condition cast member must store actor ref and its canonical target id."
Assert-Contains "scenario actor editor storage" $scenarioEventAuthoringService "ApplyEffectActorTarget.*effect\.ActorRef\s*=\s*ScenarioCastMemberReferenceCatalog\.CopyActorRef.*effect\.TargetId\s*=\s*candidate\.TargetId.*effect\.SurvivorId\s*=\s*candidate\.TargetId" "Picking a future survivor effect cast member must store actor ref and canonical survivor id."
Assert-Contains "scenario actor story link" $scenarioStoryAuthoringTypedService "SetStoryCharacterActor.*character\.ActorRef = ScenarioCastMemberReferenceCatalog\.CopyActorRef" "Story character actor linking must set only ScenarioNpcDefinition.ActorRef."
Assert-Contains "scenario actor story link" $scenarioStoryCharacterActorLinkSectionBuilder "Advanced: internal id.*It never changes.*StoryAuthoringCommands\.ClearStoryCharacterActor.*ScenarioCastMemberPickerBuilder\.BuildSection" "Story actor link UI must be explicit, clearable, and keep CharacterId flow intact."
Assert-Contains "scenario actor story labels" $scenarioStoryFocusedEditorDocumentBuilder "FormatCharacterLabel\(definition,\s*id\)" "Focused story editor must display actor-backed labels while preserving character ids as action tokens."
Assert-Contains "scenario actor story labels" $scenarioQuestAuthoringContentBuilder "FormatCharacterLabel\(definition,\s*id\)" "Quest/story overview must display actor-backed labels while preserving character ids as action tokens."
Assert-Contains "focused timeline editor grouping" $scenarioAuthoringPresentationBuilder "focused_trigger_header.*focused_trigger_what.*focused_trigger_when.*focused_action_header.*focused_action_when.*focused_action_what.*focused_action_conditions.*focused_action_advanced" "Trigger and scheduled-action focused editors must present summary-first WHEN/WHAT/CONDITIONS/ADVANCED groups."
Assert-Contains "focused scheduled action summary" $scenarioAuthoringPresentationBuilder "ScenarioTimelineCreatorText\.ScheduledActionName.*No effects yet - this entry does nothing when it fires" "Scheduled actions must reuse creator-language summaries and explain an empty effect list."
Assert-Contains "focused world event grouping" $scenarioWorldEventFocusedEditorDocumentBuilder "focused_world_event_header.*focused_world_event_type.*focused_world_event_when.*focused_world_event_conditions.*focused_world_event_advanced.*focused_world_event_footer" "World-event focused editors must present summary-first WHEN/WHAT/CONDITIONS/ADVANCED groups and one footer."
Assert-Contains "focused story editor grouping" $scenarioStoryFocusedEditorDocumentBuilder "AppendUsages\(items,\s*definition,\s*ScenarioReferenceTargetKind\.Stage.*AppendUsages\(items,\s*definition,\s*ScenarioReferenceTargetKind\.IntercomStep.*WHAT / DIALOGUE & CHOICES.*CONDITIONS.*ADVANCED / ROUTING.*WHAT / OUTCOMES" "Stage and intercom focused editors must reuse the reference index and group dialogue, conditions, routing, and outcomes."
Assert-Contains "focused conversation grouping" $scenarioQuestAuthoringContentBuilder "(?=.*FormatConversationSummary)(?=.*story_conversation_when_)(?=.*WHAT / PARTICIPANTS)(?=.*WHAT / SCRIPT)(?=.*story_conversation_advanced_)(?=.*story_conversation_footer_)" "Conversation editors must present a plain-language summary, WHEN/WHAT/ADVANCED groups, and one action footer."
Assert-Contains "scenario actor timeline labels" $scenarioTimelineBuilder "ResolveDisplayName\(definition,\s*actorRef,\s*false,\s*true.*GameplayScheduleCommands\.OpenFutureSurvivor\(i\)" "Timeline survivor entries must use actor-backed names and deep-link future survivors to the cast editor."
Assert-Contains "scenario actor timeline labels" $scenarioPublishAuthoringContentBuilder "effect\.ActorRef.*ScenarioCastMemberReferenceCatalog\.ResolveDisplayName" "Publish timeline chips must prefer actor-backed future survivor names."
Assert-Contains "scenario actor validation" $gateConditionValidationRule "people\.condition\.deleted_actor.*pick an existing cast member" "Gate validation must report deleted cast member actor refs with an actionable fix."
Assert-Contains "scenario actor validation" $schedulingValidationRule "people\.effect\.deleted_actor.*pick an existing future survivor" "Scheduled effect validation must report deleted future-survivor actor refs with an actionable fix."
Assert-Contains "actor authoring capability contract" $actorAuthoringCapabilities "enum ActorAuthoringFieldValueType.*Bool.*Int.*Float.*String.*StringEnum.*Color" "G6 provider contract must keep the supported authoring value types narrow."
Assert-Contains "actor authoring capability contract" $actorAuthoringCapabilities "interface IActorAuthoringCapabilityProvider.*ProviderId.*ProviderModId.*GetFields" "G6 providers must declare actor-authoring fields through a narrow provider contract."
Assert-Contains "actor authoring capability contract" $actorAuthoringCapabilities "class ActorAuthoringFieldDefinition.*public string Id.*public string Label.*public ActorAuthoringFieldValueType ValueType.*public string ComponentId.*public ActorKind\[\] ApplicableActorKinds.*public string RequiredModId.*public string HelpText" "G6 field definitions must expose id, label, value type, component, applicable actor kinds, required mod id, and help text."
Assert-Contains "actor authoring capability registry" $actorAuthoringCapabilities "interface IActorAuthoringCapabilityRegistry.*RegisterProvider\(IActorAuthoringCapabilityProvider provider\).*GetFields\(ActorKind actorKind\)" "G6 registration must stay actor-authoring-specific, not a generic capability registry."
Assert-Contains "actor authoring capability registry" $apiIds "ActorAuthoringCapabilities = ""GameRuntime\.ActorAuthoringCapabilities""" "G6 registry must have a well-known ModAPI registry id."
Assert-Contains "actor authoring capability registry" $bootstrap "IActorAuthoringCapabilityRegistry actorAuthoringCapabilities = new ActorAuthoringCapabilityRegistry\(\);.*RegisterApi\(GameRuntimeApiIds\.ActorAuthoringCapabilities, actorAuthoringCapabilities\)" "ShelteredAPI must register the actor-authoring registry through the existing ModAPIRegistry pattern."
Assert-Contains "actor authoring provider registration" $scenarioActorAuthoringRegistry "_providers\[provider\.ProviderId\] = provider.*GetFields\(ActorKind actorKind\)" "G6 registry must surface registered provider fields by actor kind."
Assert-Contains "actor authoring example provider" $scenarioDevActorAuthoringProvider "(?=.*ScenarioDevActorAuthoringCapabilityProvider)(?=.*ActorAuthoringFieldValueType\.Bool)(?=.*ActorAuthoringFieldValueType\.Int)(?=.*ActorAuthoringFieldValueType\.Float)(?=.*ActorAuthoringFieldValueType\.String)(?=.*ActorAuthoringFieldValueType\.StringEnum)(?=.*ActorAuthoringFieldValueType\.Color)" "A dev-gated provider must prove the full supported value-type set."
Assert-Contains "actor authoring payload round-trip" $scenarioActorAuthoringStore "SetValue\(FamilyMemberConfig member,\s*ActorAuthoringFieldDefinition field,\s*string value\).*ScenarioActorComponentDefinition.*component\.PayloadJson = WriteField" "G6 field writes must round-trip through ScenarioActorComponentDefinition payload envelopes."
Assert-Contains "actor authoring deterministic payload" $scenarioActorAuthoringStore "keys\.Sort\(StringComparer\.Ordinal\).*ManualJson\.Serialize\(next,\s*false\)" "G6 key/value payload JSON must be deterministic."
Assert-Contains "actor authoring editor UI" $scenarioAuthoringContracts "ModFieldList.*ScenarioSurvivorModFieldControlKind.*Toggle.*Stepper.*Text.*Enum.*Color" "Survivor editor contracts must expose the expected mod-field control kinds."
Assert-Contains "actor authoring editor UI" $scenarioSurvivorWorkspaceDocumentBuilder "BuildSurvivorModFieldsSection\(member,\s*scope,\s*index\).*Title = ""Mod Fields"".*ScenarioAuthoringInspectorSectionLayout\.ModFieldList" "Focused survivor editor must add a Mod Fields section only when provider fields or gated payload notices exist."
Assert-Contains "actor authoring editor UI" ($scenarioAuthoringWindowRenderer + $scenarioAuthoringShellRenderer) "DrawModFieldRow.*DrawEditableProperty.*DrawColorPreview.*ExecuteCommand\(row\.ColorRow\.OpenColorPickerCommand\).*SurvivorColorPickerRequestId.*OpenSurvivorColorPicker" "Mod fields must render text controls and route color swatches through the semantic typed command path before opening the ModAPI color picker."
Assert-Contains "actor authoring commands" $scenarioCharacterEditorAuthoringService "CharacterEditorCommandKind\.ToggleField.*HandleModFieldCommand.*ScenarioActorAuthoringFieldStore\.SetValue" "Mod field controls must mutate actor component payloads through the shared field store."
Assert-Contains "actor authoring missing provider gate" $scenarioSurvivorWorkspaceDocumentBuilder "Missing provider:.*Payload for.*is preserved but hidden until that mod/API is registered" "Missing provider payloads must be preserved and shown as gated notices instead of editable fields."
Assert-Contains "actor authoring dependency detection" $scenarioModReferenceReason "ActorAuthoringComponent" "Dependency reports must have a reason for mod-owned actor authoring components."
Assert-Contains "actor authoring dependency detection" $scenarioModDependencyDetector "AddActorComponents\(.*ScenarioModReferenceReason\.ActorAuthoringComponent" "ScenarioModDependencyDetector must record provider mod IDs referenced by authored actor components."
Assert-Contains "scenario survivor actor runtime" $scheduledSurvivorRuntimeService "BindFutureSurvivor\(definition,\s*survivor,\s*spawned\)" "Future survivor immediate materialization must bind spawned FamilyMember identities."
Assert-Contains "scenario survivor ask-to-join runtime" $scheduledSurvivorRuntimeService "_recruitBindingService\.ScheduleAskToJoin\(definition,\s*survivor,\s*0f,\s*out message\)" "Future survivor ask-to-join scheduling must route through the recruit binding service."
Assert-Contains "scenario survivor ask-to-join runtime" $scenarioFamilyMemberFactory "ScheduleRecruit\(.*out FamilySpawner\.CharacterAttributes queuedAttributes.*CreateAttributes\(config\).*attributes\.Add\(queuedAttributes\)" "Recruit scheduling must expose the exact queued vanilla attributes object for visitor correlation."
Assert-Contains "scenario survivor ask-to-join runtime" $scenarioFutureSurvivorRecruitBindingService "object\.ReferenceEquals\(pending\.QueuedAttributes,\s*queuedAttributes\)" "Ask-to-join visitor correlation must match the exact queued attributes object."
Assert-Contains "scenario survivor ask-to-join runtime" $scenarioFutureSurvivorRecruitBindingService "_actorResolver\.BindMaterializedFamilyMember\(.*pending\.Definition,\s*actorRef,\s*member" "Accepted ask-to-join visitors must bind the recruited FamilyMember to the scenario actor."
Assert-Contains "scenario survivor ask-to-join runtime" $scenarioFutureSurvivorRecruitBindingService "_actorResolver\.BindMaterializedFamilyMember\(.*pending\.Survivor\.Survivor,\s*pending\.Survivor\.ActorComponents,\s*out bindMessage\)" "Accepted ask-to-join visitors must hydrate authored survivor components onto the live FamilyMember actor."
Assert-Contains "scenario survivor actor runtime" $scenarioActorResolver "BindMaterializedFamilyMember\(.*FamilyMemberConfig authoredConfig.*HydrateActor\(definition,\s*familyActor\.Id,\s*actorRef,\s*authoredConfig,\s*components,\s*null\).*_actors\.Destroy\(requestedId,\s*ActorDestroyReason\.Replaced\)" "Materialized scenario-owned synthetic actors must transfer authored state to the live family actor and be removed as replaced."
Assert-Contains "scenario survivor ask-to-join runtime" $shelteredCustomScenarioPatches "HarmonyPatch\(typeof\(NpcVisitManager\),\s*""CreateNpcVisitor""\).*OnVisitorCreated" "Scenario patches must observe vanilla joiner visitor creation for queued-attribute correlation."
Assert-Contains "scenario survivor ask-to-join runtime" $shelteredCustomScenarioPatches "HarmonyPatch\(typeof\(FamilyManager\),\s*""AdoptNpc""\).*OnNpcAdopted" "Scenario patches must bind accepted joiner visitors after FamilyManager.AdoptNpc creates the FamilyMember."
Assert-Contains "scenario survivor ask-to-join runtime" $shelteredCustomScenarioPatches "HarmonyPatch\(typeof\(NpcVisitManager\),\s*""OnNpcFinished""\).*OnVisitorFinished" "Scenario patches must clear rejected or departed scenario visitors without double-binding."

Assert-Contains "authoring inventory write-through" $scenarioAuthoringInventoryProjectionService "PlanProjectionDeltas\(.*newQuantity - oldQuantity" "The editor must reconcile authored inventory by authored-vs-last-projected deltas."
Assert-Contains "authoring inventory write-through" $scenarioAuthoringInventoryProjectionService "BuildProjectionSeed\(.*Math\.Min\(pair\.Value,\s*liveQuantity\)" "Editor reload/base-switch projection must seed from live storage without claiming extra live-only items."
Assert-Contains "installed inventory random-start ownership" $scenarioInventoryApplyService 'if \(\(inventory\.Items == null \|\| inventory\.Items\.Count == 0\) && !inventory\.OverrideRandomStart\).*if \(!inventory\.OverrideRandomStart\)' "OverrideRandomStart must remain centralized in ShelteredAPI's installed runtime inventory apply path."
Assert-NotContains "installed inventory excludes editor projection" $scenarioInventoryApplyService "ScenarioAuthoring|Projection" "ShelteredAPI's installed runtime inventory apply path must not depend on editor projection state."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "TryReconcileLiveTruth\(.*SnapshotsEqual\(previous,\s*authored\).*BuildLiveInventorySnapshot" "Editor inventory reconciliation must adopt native shelter storage into the draft when live storage changes."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "ReplaceStartingInventory\(definition\.StartingInventory,\s*live\)" "Live shelter storage changes must replace the authored starting inventory list."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "DraftUpdated\s*=\s*true" "Reverse reconciliation must report draft updates so the editor can mark inventory dirty."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "SnapshotsEqual\(IDictionary<string,\s*int> left,\s*IDictionary<string,\s*int> right\)" "Live-truth reconciliation must have a no-op equality guard to prevent feedback loops."
Assert-Contains "authoring inventory write-through" $scenarioAuthoringInventoryProjectionService "IsPlaytesting\(\).*playtest owns the live apply pipeline" "Authoring write-through must be skipped while playtest owns apply."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "LiveTruthPollSeconds\s*=\s*1f.*TryReconcileLiveTruth" "Authoring inventory must poll native storage on a modest cadence."
Assert-Contains "authoring inventory live-truth" $scenarioAuthoringInventoryProjectionService "MarkDraftChanged\(ScenarioDirtySection\.Inventory,\s*ScenarioEditCategory\.Inventory\)" "Reverse reconciliation must mark the scenario draft dirty."
Assert-Contains "authoring inventory write-through" $scenarioGameplayScheduleAuthoringService "FinishStartingInventoryMutation\(session.*TryProject" "Starting inventory edit actions must write through to native shelter storage."
Assert-NotContains "authoring inventory live-truth" $scenarioAuthoringCommandHandlers "ActionCaptureInventory|ActionCaptureInventoryConfirm|FocusedKindCaptureInventory" "Explicit inventory capture actions must stay retired."
Assert-Contains "authoring inventory write-through" $scenarioBaseModeReloadService "QueueSavedDraftReload" "Base-mode changes must continue through the saved draft reload path."
Assert-Contains "authoring base-mode reload session refresh" $scenarioAuthoringSessionLifecycle "existing\.BaseMode == baseMode.*existing\.LaunchSaveType == launchSaveType" "A same-draft pending session may be reused only when its base mode and launch save type still match the saved draft."
Assert-Contains "authoring base-mode reload session refresh" $scenarioAuthoringSessionLifecycle "string\.Equals\(existing\.DraftId, draftId.*existing\.BaseMode == baseMode.*existing\.LaunchSaveType == launchSaveType.*existing\.StartupSaveId.*existing\.StartupSaveSlot" "Same-draft pending bootstrap reuse must be gated by the complete launch identity instead of draft id alone."
Assert-Contains "authoring base-mode reload session refresh" $scenarioAuthoringSessionLifecycle "Replacing pending draft bootstrap.*staleDraft=.*staleBase=.*staleSaveType=.*staleStartupSave=.*staleSlot=.*replacementDraft=.*replacementBase=.*replacementSaveType=.*replacementStartupSave=.*replacementSlot=" "Base-mode reload diagnostics must record the complete stale and replacement launch identities."
Assert-Contains "authoring inventory write-through" $scenarioAuthoringBootstrapService "ResetForCurrentWorld\(editorSession\).*TryProject\(editorSession,\s*""authoring bootstrap""" "Draft reload/base-switch bootstrap must re-project authored starting inventory."
Assert-Contains "authoring inventory write-through" $scenarioAuthoringBootstrapService "UpdateLiveTruth\(_editorService\.CurrentSession\)" "Authoring bootstrap must keep live shelter storage and the draft converged."
Assert-Contains "authoring world-loading simulation resume" $scenarioAuthoringPauseService "ReleasePauseForRunningSimulation.*ReleasePause\(reason\).*!PauseManager\.isPaused && Time\.timeScale <= 0f.*Time\.timeScale = 1f" "World-loading release must recover a zero timescale captured during a shelter scene transition when no pause remains."
Assert-Contains "authoring world-loading simulation resume" $scenarioAuthoringBootstrapService "ReleasePauseForRunningSimulation\(""World-loading shell opened before draft warmup completed\.""\)" "Draft bootstrap must explicitly resume simulation so Stasis can initialize ExpeditionMap."
Assert-Contains "opening-cutscene simulation resume" $scenarioOpeningCutsceneAuthoringService "ReleasePauseForRunningSimulation\(""Opening cutscene preview started\.""\)" "Opening cutscene preview must share the controlled running-simulation release seam."
Assert-NotContains "NPC color RNG transpiler exclusion" $scenarioRngPatches 'NpcVisitManager\|[^""\r\n]*GetRandomNpcColor' "NPC palette selection must not use the generic RNG transpiler because Surrounded exercises it during quest bootstrap."
Assert-Contains "fixed-seed RNG patch readiness" $scenarioSeedPolicy "ScenarioRngPatches\.Install\(\).*ModRandom\.ResetForSaveSeed\(seed\).*ModRandomBridge\.SetScenarioFixedSeedActive\(true\)" "Fixed-seed activation must install RNG redirects before changing the deterministic seed or enabling the bridge."
Assert-NotContains "vanilla startup RNG patch deferral" $shelteredApiRuntimeBootstrap "ScenarioRngPatches\.Install" "Vanilla and random-seed startup must not eagerly install the fixed-seed-only RNG redirect batch."
Assert-Contains "RNG manifest reflection reuse" $scenarioRngPatches "MethodInfo\[\] methods = type\.GetMethods.*for \(int j = 0; j < names\.Length; j\+\+\).*for \(int k = 0; k < methods\.Length; k\+\+\)" "RNG installation must enumerate each declaring type once instead of repeating reflection for every manifest name."
Assert-Contains "RNG patch publication" $scenarioRngPatches "private static volatile bool _installed" "Fixed-seed activation can race with runtime policy entry, so RNG patch installation state must publish across threads."
Assert-Contains "authoring inventory contracts" $scenarioVerification "VerifyInventoryProjectionReconciliation.*liveAdd.*liveRemove.*SnapshotsEqual" "Editor verification must cover reverse live add/remove and loop prevention; installed OverrideRandomStart remains guarded separately in ShelteredAPI."
Assert-Contains "canonical shelter object discovery" ($scenarioAuthoringCaptureService + $scenarioHierarchyContentBuilder + $scenarioLiveShelterObjectCatalog) "ScenarioLiveShelterObjectCatalog\.Discover\(\).*Resources\.FindObjectsOfTypeAll<Obj_Base>\(\).*scene\.IsValid\(\)" "capture and hierarchy must share one scene-safe catalog that includes inactive base-layout objects."
Assert-NotContains "full shelter capture active-only filter" $scenarioAuthoringCaptureService "activeInHierarchy" "full capture must not exclude inactive shelter objects from the loaded scenario base."
Assert-NotContains "hierarchy object truncation" $scenarioHierarchyContentBuilder "ObjectPlacements\.Count && i < 8|items\.Count < 10" "the authoring hierarchy must list every captured and live shelter object."
Assert-Contains "map loot projection contracts" $scenarioVerification "VerifyMapLootProjectionContracts.*PlanLootRolls.*BuildLootRollSignature.*replaceGeneratedLoot without a loot table.*VisibleAtStart and HiddenUntilDiscovered" "Scenario verification must cover deterministic map loot rolls, replace semantics validation, and contradictory map flags."
Assert-Contains "seam guard contracts" $seamGuard "enum SeamRecoveryPolicy.*RetryOnce.*DisableSeamAndDegrade.*RestoreState" "SeamGuard must expose the required recovery policies."
Assert-Contains "seam guard contracts" $seamGuard "class SeamHealthSnapshot.*Name.*LastSuccess.*FailureCount.*LastError.*Degraded.*Disabled.*LastPlayerMessage" "SeamGuard health snapshots must expose per-seam health fields."
Assert-Contains "seam guard contracts" $seamGuard "Try<T>.*MarkFailure.*TryRecover.*SetPlayerMessage.*TryExecute<T>.*catch" "SeamGuard must record failure, fire policy recovery, and set an editor-facing message when a wrapped call throws."
Assert-Contains "seam guard contracts" $scenarioVerification "VerifyEditorSeamRecovery.*RetryOnce.*throw new InvalidOperationException.*attempts == 2.*RestoreState.*restored.*BuildSystemHealthLine" "Editor verification must execute retry and restore recovery and surface recorded seam failures in editor health messaging."
Assert-Contains "seam guard adoption" ($scheduledWorldEventRuntime + $scheduledJournalRuntime + $scenarioStationUpgradeService + $scenarioFutureSurvivorRecruitBindingService + $shelteredCustomScenarioPatches + $scenarioOpeningCutsceneAuthoringService + $scenarioAuthoringPresentationBuilder + $scenarioStatusBarViewModelBuilder) "SeamGuard" "High-risk scenario seams and editor health surfaces must adopt SeamGuard."
Assert-Contains "authoring inventory UI" $scenarioSuppliesWorkspaceBuilder "Open Shelter Storage" "Supplies UI must open the real vanilla Shelter Storage window for starting inventory."
Assert-Contains "authoring inventory UI" $scenarioSuppliesWorkspaceBuilder "new StorageAuthoringCommand\(\)" "Supplies UI must route starting inventory through the typed vanilla storage panel command."
Assert-NotContains "authoring inventory UI" $scenarioSuppliesWorkspaceBuilder "Live Shelter Inventory - Native Storage|Starting Items - Written to Storage|Capture Current Stockpile" "Supplies UI must not expose the old live reference grid or capture button."

Assert-Contains "supplies authored-first layout" $scenarioSuppliesWorkspaceBuilder "RootRow\(ScenarioSuppliesWorkspaceActions\.StartingItems.*RootRow\(\s*ScenarioSuppliesWorkspaceActions\.Presets.*RootRow\(ScenarioSuppliesWorkspaceActions\.Balance" "Supplies navigator must lead with Starting Items, Presets, and Balance before scheduled/live-reference documents."
Assert-Contains "supplies authored-first layout" $scenarioSuppliesWorkspaceBuilder "Id = ""live_shelter_reference"".*Expanded = false" "Supplies live shelter inventory must be a collapsed reference section."
Assert-Contains "supplies authored-first layout" ($scenarioSuppliesContentBuilder + $scenarioSuppliesWorkspaceBuilder) "(?=.*authored_starting_items)(?=.*ScenarioSuppliesWorkspaceActions\.Presets)(?=.*supplies_balance_check)" "Authored-first workspace documents must expose starting items, presets, then the balance check."
Assert-Contains "supplies preset preview" ($scenarioSuppliesContentBuilder + $scenarioSuppliesWorkspaceBuilder + $scenarioSuppliesWorkspaceVerification) "BuildPresetDocumentSections.*This preset sets.*GameplayScheduleCommands\.ApplySuppliesPreset.*document\.BackAction = _factory\.CreateBackAction.*ContainsCommand.*ApplySuppliesPreset.*!ContainsAction.*ActionFocusedEditorCancel" "Preset selection must preview stacks without mutation, expose a typed Apply command, and provide workspace Back as the cancel path."
Assert-Contains "supplies preset catalog" $scenarioSuppliesPresetCatalog "PresetScarce.*PresetBalanced.*PresetMedical.*PresetRepair.*PresetEmpty" "Starter loadout catalog must expose the scarce, balanced, medical, repair, and empty presets."
Assert-Contains "supplies preset catalog" $scenarioSuppliesPresetCatalog "GetStableItemId\(stack\.Type\)" "Preset stacks must resolve stable catalog item ids from the vanilla item catalog."
Assert-Contains "supplies normalizer policy" $scenarioSuppliesInventoryNormalizer "entry\.Quantity <= 0.*RemovedStacks\+\+.*existing\.Quantity \+= entry\.Quantity.*MergedStacks\+\+" "Normalizer must drop non-positive stacks and sum duplicate item ids."
Assert-Contains "supplies balance estimator" $scenarioSuppliesBalanceEstimator "WaterPerSurvivorPerDay.*FoodPerSurvivorPerDay.*DefaultSurvivorCount = 4" "Balance estimator must state approximate per-survivor-per-day assumptions and a default cast size."
Assert-Contains "supplies balance estimator" $scenarioSuppliesBalanceEstimator "MissingEssentials\.Add\(""No water""\).*MissingEssentials\.Add\(""No food""\).*MissingEssentials\.Add\(""No first aid""\)" "Balance estimator must flag missing water, food, and first aid essentials."
Assert-Contains "supplies preset write-through" $scenarioGameplayScheduleAuthoringService "ApplyStarterPreset\(session.*RecordAuthoringChange.*Normalize\(inventory\.Items\).*FinishStartingInventoryMutation" "Preset apply must snapshot for undo, normalize, and write through to shelter storage."
Assert-Contains "supplies verification" $scenarioVerification "VerifySuppliesAuthoring.*BuildStacks.*history\.Undo.*Normalize.*Estimate\(fixture, 3\)" "Scenario verification must cover preset stacks, undoability, duplicate merge, and balance math on a fixture."

# BUILDUX: browser personalization is stored in the existing per-user settings document.
Assert-Contains "asset browser persistence round-trip" $scenarioAssetBrowserUx "SerializeList\(IList<string> values\).*Uri\.EscapeDataString.*DeserializeList\(string value\).*Uri\.UnescapeDataString" "Favorites and recents must use a reversible encoding for arbitrary asset action ids."
Assert-Contains "asset browser persistence round-trip" $scenarioAssetBrowserUx "FavoritesKey = ""asset_browser\.favorites"".*RecentKey = ""asset_browser\.recent"".*RecentLimit = 20.*settings\.Save\(state\.Settings\)" "Favorites and capped recents must round-trip through the editor settings store."
Assert-Contains "asset browser recent typed ownership" $scenarioAuthoringCommandHandlers "case AssetBrowserCommandKind\.Select:.*SelectAsset\(state, asset\.Selection.*ScenarioAssetBrowserUx\.RecordRecent\(state, asset\.Selection\.AutomationId, _settingsService\)" "Successful asset selection must populate recents through the typed asset-browser command owner used by UI and automation."
Assert-Contains "asset browser contextual defaults" $scenarioAssetBrowserUx "FindSectionForAction\(sections, selectedActionId\).*ScenarioAuthoringTargetKind\.SceneSprite.*ScenarioAuthoringTargetKind\.Wall.*ScenarioAuthoringTargetKind\.PlaceableObject.*ScenarioStageKind\.BunkerBackground.*return RecentFilter" "Browser defaults must prefer the selected asset/target, then stage context, and finally Recent instead of All."
Assert-Contains "asset browser card favorite star" $scenarioAuthoringWindowRenderer "HandleAssetFavoriteStarInput.*ExecuteRendererCommand\(RendererInteractionCommand\.ForKey\(.*ActionRendererAssetFavoriteTogglePrefix.*current\.Use\(\).*BuildAssetFavoriteStarRect.*cardRect\.x \+ 5f.*cardRect\.yMax - 29f" "Every browser card must expose a bottom-left favorite star routed through the typed renderer-command path and consumed before card selection or placement."
Assert-NotContains "asset browser card favorite star" $scenarioAssetBrowserRenderer "Add Favorite|Favorited" "The detail-pane favorite button must stay retired so the card star is the only favorite affordance."
Assert-Contains "weather effect preview tint" $scenarioWeatherEffectCatalog "PreviewTint = previewTint.*TryResolveParticleTint.*particles\.startColor.*TryResolveSpriteTint.*renderer\.color.*TryResolveMaterialTint.*_TintColor.*_Color" "Weather previews must derive tint from material color, particle start color, and sprite-renderer color."
Assert-Contains "weather effect preview tint" ($scenarioAssetAuthoringContent + $scenarioAuthoringWindowRenderer) "PreviewTint = target\.PreviewTint.*HasPreviewTint = target\.HasPreviewTint.*DrawSpritePreview\(previewRect, action\.PreviewSprite, action\.Emphasized, action\.HasPreviewTint" "Weather tint metadata must reach asset cards and the shared preview renderer."

# FEEDBACKUX: dense Publish navigation stays readable, sections are searchable,
# and both plain and rich hover help wait long enough to avoid accidental popups.
Assert-Contains "publish compact navigation label" $scenarioStageNavigation 'case ScenarioStageKind\.Publish:\s*return "Publish";' "the constrained top navigation and timeline ribbon label must use the compact Publish name."
Assert-Contains "publish compact window title" $scenarioAuthoringWindowRegistry 'ScenarioAuthoringWindowIds\.Publish, "Publish"' "the Publish workspace title must fit the timeline ribbon's fixed title column."
Assert-Contains "publish contextual search" $scenarioAuthoringWindowRenderer 'workspace_section_search\..*Filter publish sections, actions, and details.*SectionMatchesContextSearch' "the Publish disclosure grid must expose a contextual search field and filter its visible sections."
Assert-Contains "publish contextual search semantics" $scenarioRendererActionManifest 'workspace_section_search\.publish' "automation must be able to set the Publish contextual search through the renderer action manifest."
Assert-Contains "publish search input capture" $scenarioAuthoringShellRenderer '_workspaceSearchFocused.*textFieldFocused = _buildPaletteSearchFocused\s*\|\| _workspaceSearchFocused' "typing in the Publish search field must be captured by the authoring shell."
Assert-Contains "plain tooltip dwell" $scenarioAuthoringAnimationService 'TooltipShowDelaySeconds = 0\.80f' "plain tooltips must wait 800 ms before opening."
Assert-Contains "rich tooltip dwell" $scenarioAuthoringTooltipRenderer 'RichHoverDwellSeconds = 0\.90f' "rich hover cards must wait 900 ms before opening."
Assert-Contains "readable search fields" $scenarioUiStyleSheet "SearchField\s*=\s*BuildField\(accentNeutralCorner, accentActiveCorner, palette\.TextPrimary" "Search inputs must use a light parchment field with the primary dark palette ink and a distinct focused surface."
Assert-Contains "readable search fields" ($scenarioGlobalSearchRenderer + $scenarioAssetBrowserRenderer) "Styles\.SearchField.*DrawSearchPlaceholder.*DrawFieldFocusBorder" "Global and asset browser search fields must share readable placeholder and focus treatment."
Assert-NotContains "ellipsis-free measured labels" $scenarioUiStyleSheet 'FitLabelWithEllipsis|const string ellipsis|"\.\.\."' "The shared measured-label helper must never synthesize truncation dots."
Assert-NotContains "render-safe atlas icon lookup" $scenarioUiAtlasSkin 'private static AtlasSprite ResolveRole\(string role\).*Resources\s*\.\s*FindObjectsOfTypeAll|private static AtlasSprite ResolveRole\(string role\).*EnsureScanned' "icon lookup reachable from OnGUI must only read the atlas cache and must never enumerate Unity's global object registry."
Assert-Contains "render-safe atlas icon lookup" $scenarioUiAtlasSkin 'private static AtlasSprite ResolveRole\(string role\).*return Cache\.TryGetValue' "icon lookup reachable from OnGUI must be a cache-only operation with a text-glyph fallback when no atlas was explicitly prepared."

$assetCategoryLabels = @([System.Text.RegularExpressions.Regex]::Matches($scenarioAssetBrowserUx, 'return Label\("([^"]+)"') |
    ForEach-Object { $_.Groups[1].Value })
$duplicateAssetCategoryLabels = @($assetCategoryLabels | Group-Object | Where-Object { $_.Count -gt 1 })
if ($assetCategoryLabels.Count -lt 6 -or $duplicateAssetCategoryLabels.Count -gt 0) {
    $failures.Add("asset browser category labels: short category names must be present and unique; source/subtype belongs in secondary text")
}

Assert-Contains "scenario runtime retry" $runtimeContracts "int CatalogRevision" "definition catalog service must expose a revision for same-session retry gating."
Assert-Contains "scenario runtime retry" $runtimeOrchestrator "MarkApplyBlocked" "failed definition resolution must be tracked as blocked instead of applied."
Assert-Contains "scenario runtime retry" $runtimeOrchestrator "CatalogRevision" "blocked scenario bindings must be reconsidered after catalog refresh."
Assert-Contains "scenario runtime retry" $runtimeOrchestrator "MissingDefinition" "missing scenario definitions must be a retryable blocked state."
Assert-Contains "scenario runtime retry" $catalogRefreshCoordinator "UpdateActiveScenarioApply" "definition catalog refresh must actively ask the runtime orchestrator to retry the active binding in the same session."
Assert-Contains "scenario runtime retry" $scenarioDefinitionModule "ScenarioDefinitionCatalogRefreshCoordinator" "the catalog refresh coordinator must wrap the registered definition catalog service."
Assert-Contains "scenario runtime retry" $scenarioRuntimeOutcomeVerification "VerifyMissingDefinitionRefreshRetry" "runtime verification must cover missing definition, blocked apply, restored definition, catalog refresh, then success."
Assert-Contains "scenario runtime retry" $scenarioRuntimeOutcomeVerification "Catalog refresh did not cause the blocked active binding to retry and apply" "runtime verification must assert refresh-driven retry success."

Assert-Contains "test console execution outcomes" $scenarioExecutionLog "Scheduled.*Fired.*SkippedConditionFalse.*FailedWithError.*OnceAlreadyConsumed" "execution log must retain the full authored runtime outcome vocabulary."
Assert-Contains "test console ring buffer" $scenarioExecutionLog "Capacity\s*=\s*128.*_next\s*=\s*\(_next\s*\+\s*1\)\s*%\s*Capacity" "execution log must be a bounded ring buffer."
Assert-Contains "test console closed cost" $scenarioExecutionLog "if \(!Enabled\)\s*return;" "closed test console logging must have a cheap no-allocation branch."
Assert-Contains "test console scheduler outcomes" $scenarioScheduleRuntimeCoordinator "OnceAlreadyConsumed.*SkippedConditionFalse.*FailedWithError.*ManuallyFired" "scheduler must record once, condition, failure, and manual-fire outcomes."
Assert-Contains "test console fire now" $scenarioTestConsole "TryFireNow.*_previewSession\.TryFireRuntimeElement" "the editor test console must route manual runtime firing through the typed preview-session operation seam."
Assert-Contains "test console time bound" $scenarioTestConsole "MaximumJumpHours\s*=\s*72.*MaximumMinutesPerRequest.*Math\.Min\(60, remaining\)" "time-control seam must use bounded hourly increments."
Assert-NotContains "test console time safety" $scenarioTestConsole "Time\.timeScale\s*=" "test console time controls must not change Unity time scale."
Assert-Contains "test console controls UI" $scenarioTestConsoleContent "\+1 hour.*\+1 day.*Run until next authored event" "Test stage must expose outcome-oriented safe time controls."
Assert-Contains "test console observability UI" $scenarioTestConsoleContent "Flags / milestones.*Quest states" "Test stage must expose live flags and quest-state observability."
Assert-Contains "test console execution log UI" $scenarioTestConsoleContent "Execution log \(newest first\)" "Test stage must expose the newest-first execution log."
Assert-Contains "test console upcoming UI" $scenarioTestConsoleContent "Next authored events" "Test stage must expose upcoming authored events."
Assert-Contains "typed test console actions" $scenarioTestConsoleCommands "ScenarioTestConsoleCommandHandler\s*:\s*IScenarioCommandHandler.*ScenarioTestConsoleCommandKind\.AdvanceOneHour.*TryAdvanceOneHour.*ScenarioTestConsoleCommandKind\.FireNow.*TryFireNow" "authoring command pipeline must execute typed test console commands without parsing action IDs."
Assert-NotContains "test console service location" $scenarioTestConsoleCommands "ScenarioCompositionRoot\.Resolve|TryDecodeTokenActionId|TryHandle\(" "test console commands must use injected dependencies and typed payloads."
Assert-Contains "typed publish actions" $scenarioPublishCommandHandler "ScenarioPublishCommandHandler\s*:\s*IScenarioCommandHandler.*ScenarioPublishCommandKind\.AcceptWarning.*publishCommand\.Fingerprint.*publishCommand\.Note" "publish warning acceptance must carry typed fingerprint and note payloads."
Assert-NotContains "publish action parsing" $scenarioPublishCommandHandler "StartsWith\(|Substring\(|TryHandle\(" "publish commands must not parse action IDs."

Assert-Contains "deferred patch retry" $deferredPatchCoordinator "ApplyingGroups" "deferred patch coordinator must prevent recursive same-trigger retries."
Assert-Contains "deferred patch retry" $deferredPatchCoordinator "LastFailures" "deferred patch coordinator must record failed groups for diagnostics."
Assert-Contains "deferred patch retry" $deferredPatchCoordinator "AppliedGroups\.Add\(groupKey\)" "deferred patch groups must only be marked applied after ApplyAssembly succeeds."
Assert-Contains "deferred patch retry" $deferredPatchCoordinator "remains retryable on a later trigger" "failed deferred patch groups must log that they remain retryable."

Assert-Contains "Unity log filtering" $unityLogFilter "type == LogType\.Exception \|\| type == LogType\.Error \|\| type == LogType\.Assert" "Unity log filter must never suppress errors, asserts, or exceptions."
Assert-Contains "Unity log filtering" $unityLogFilter "DisableUnityLogSuppression" "Unity log suppression must have a manager/debug override."
Assert-Contains "Unity log filtering" $unityLogFilter "SuppressedCounts" "Unity log suppression must count suppressed messages by category."
Assert-Contains "Unity log filtering" $pluginRunner "UnityLogFilter\.LogSuppressionSummary" "PluginRunner must emit a Unity log suppression summary."
Assert-Contains "Unity log filtering" $shelteredLogNormalizers "type == LogType\.Exception \|\| type == LogType\.Error \|\| type == LogType\.Assert" "Sheltered suppression normalizers must be severity-aware."

Assert-Contains "Nexus verification" $nexusInstallService "VerifyInstalledMod" "Nexus install flow must verify the copied install before reporting success."
$publishNexusPackage = Read-ContractMethod $nexusInstallService 'private bool PublishVerifiedPackage('
Assert-Contains "Nexus replacement rollback" $publishNexusPackage 'Directory\.Move\(target, backup\);.*catch \(Exception ex\).*if \(preserveJournal\).*if \(published\)\s*Directory\.Move\(target, payload\);\s*Directory\.Move\(backup, target\);.*Backup restored after failed install\.' "a failed swap after backing up the installed mod must restore it and report the restoration."
$installNexusPackage = Read-ContractMethod $nexusInstallService 'private NexusInstallResult InstallNexusPackage('
Assert-Contains "Nexus staged verification failure" $installNexusPackage 'if \(!VerifyInstalledMod\(sourceModRoot, stagedPath, [^\r\n]+\)\)\s*\{\s*errorMessage = "Install verification failed: " \+ errorMessage;\s*return null;\s*\}.*if \(!PublishVerifiedPackage\(.*finally\s*\{\s*if \(!preserveJournal\)\s*TryDeleteDirectory\(attempt\);' "failed verification must report the error and clean up staging before publishing any mod, including on a fresh install."
Assert-Contains "Nexus verification" $nexusInstallService "VerifyCopiedFiles" "Nexus install verification must compare extracted files to installed files."
Assert-Contains "Nexus verification" $nexusModsTab "Install verified:" "Nexus UI must surface install verification details."

Assert-Contains "runtime API compatibility gate" $modAbout "requiredModApiVersion" "runtime About.json metadata must include ModAPI compatibility fields."
Assert-Contains "runtime API compatibility gate" $modAbout "requiredShelteredApiVersion" "runtime About.json metadata must include ShelteredAPI compatibility fields."
Assert-Contains "runtime API compatibility gate" $pluginManager "IsRuntimeApiCompatible" "PluginManager must gate incompatible mods before activation."
Assert-Contains "runtime API compatibility gate" $pluginManager "before assembly load" "incompatible runtime metadata must block load before type activation."
Assert-Contains "runtime API compatibility gate" $runtimeApiCompatibility "IsVersionAtLeast\(string current,\s*string required\).*return false" "version comparison must fail closed when current or required versions are missing or malformed."
Assert-Contains "runtime API compatibility gate" $runtimeApiCompatibility "declared requirement is malformed" "malformed declared API requirements must block loading."
Assert-Contains "runtime API compatibility gate" $runtimeApiCompatibility "runtime version is.*unavailable" "missing or unreadable runtime API versions must block declared requirements."
Assert-Contains "runtime API compatibility gate" $runtimeApiCompatibility "runtime version '.*malformed" "malformed runtime API versions must block declared requirements."
Assert-Contains "runtime API compatibility gate" $runtimeApiCompatibility "currentVersion\.CompareTo\(requiredVersion\) < 0" "too-old runtime API versions must block declared requirements."
Assert-Contains "runtime API compatibility gate" $pluginManager "FindLoadedRuntimeAssembly\(apiName\)" "ShelteredAPI requirements must fail when ShelteredAPI is not already loaded."

Assert-Contains "runtime object panels" $runtimeObjectPanels "CreateContext\(registration,\s*target,\s*member\)" "object panel callbacks must receive a context built from the clicked target object."
Assert-Contains "runtime object panels" $runtimeObjectPanels "target\.objectId\.ToString\(\)" "object panel context ObjectId must resolve to the clicked object's stable objectId when available."
Assert-Contains "runtime object panels" $runtimeUiContracts "public ObjectManager\.ObjectType ObjectType" "object panel context must expose the clicked object's ObjectType for store and workstation routing."

Assert-Contains "animated sprite frame override clear" $scenarioSpriteSwapRuleEditor "ClearActiveRulesForTarget.*ClearAnimationFrameRules" "sprite_swap clear must remove saved animated frame rules as well as static target swaps."
Assert-Contains "animated sprite frame identity" $scenarioSpriteSwapRuleEditor "FrameIdentityMatches.*AnimationFrameIndex.*AnimationFrameRuntimeSpriteKey" "frame override lookup must match by frame index or runtime frame key."
Assert-Contains "animated sprite frame revert" $scenarioSpriteSwapAuthoringService "RevertAnimationFrame.*ClearPersistedAnimationFrameRule" "Revert Frame must remove the persisted frame override for the current frame."
Assert-Contains "animated sprite revert all" $scenarioSpriteSwapAuthoringService "RevertAnimation\(.*ClearPersistedAnimationFrameRules" "Revert Animation must remove all persisted frame overrides for the asset."
Assert-Contains "animated sprite clear reapply" $scenarioSpriteSwapAuthoringService "ClearPersistedAnimationFrameRule.*ClearAnimationFrameRule.*_sceneAssetPreview\.RefreshSpriteSwaps" "clearing a persisted frame override must refresh sprite swaps through the editor-owned preview port immediately."
Assert-Contains "animated sprite runtime restore" $scenarioSpriteRuntimeMutationService "Configure\(.*RestoreRemovedReplacement\(replacements\).*_swaps\.Clear" "frame-swap driver must restore a displayed frame when its override is removed or changed."

Assert-Contains "UI extension facade" $uiFacade "public static UICloneResult CloneElement\(GameObject template,\s*Transform parent,\s*UICloneOptions options\)" "ShelteredUI must expose focused safe-clone options and result DTOs."
Assert-Contains "UI extension facade" $uiFacade "BindButtonClick<TContext>" "ShelteredUI must support safe per-item button context capture."
Assert-Contains "UI extension results" $uiExtensionContracts "ReadOnlyCollection<string> Warnings" "best-effort UI operations must expose warnings."
Assert-Contains "UI extension listener stripping" $uiExtensionService "listener\.onClick\s*=\s*null.*listener\.onHover\s*=\s*null" "safe clone/reset must clear inherited UIEventListener delegates."
Assert-Contains "UI extension button binding" $uiExtensionService "UIButtonBindingMode\.Replace.*EventDelegate\.Set\(button\.onClick,\s*callback\).*EventDelegate\.Add\(button\.onClick,\s*callback\)" "button binding must deliberately distinguish replacement from append behavior."
Assert-Contains "UI extension colors" $uiExtensionService "TweenColorRecord.*record\.Tween\.from\s*=\s*record\.From.*record\.Widget\.color\s*=\s*record\.Color" "color restore must restore tween and widget state."
Assert-Contains "UI extension lifecycle" $uiExtensionService "PanelLifecycleSubscription<TPanel>.*UIEvents\.OnPanelClosed\s*\+=\s*OnClosed.*UIEvents\.OnPanelClosed\s*-=\s*OnClosed" "typed panel lifecycle subscriptions must be disposable."
Assert-Contains "UI tooltip restoration" $uiTakeover "RestoreHover\(go,\s*bindingKey,\s*previous\).*ModTooltip\.Hide\(\)" "tooltip bindings must release or restore hover state when a takeover is restored."

Assert-Contains "runtime stores" $shelteredStores "public static IItemStore ForObject\(string ownerId,\s*Obj_Base targetObject" "stores must expose object-scoped mod storage for object-attached containers like fridges."
Assert-Contains "runtime stores" $shelteredStores "BuildObjectStoreId\(targetObject\)" "object-scoped stores must use a centralized object store id helper."
Assert-Contains "runtime stores" $shelteredStores "public static IItemStore FindNearestObjectStore" "stores must expose nearest object-store lookup for stove-to-fridge ingredient routing."
Assert-Contains "runtime stores" $shelteredStores "Transfer\(store,\s*transferStore" "container request helper must move items out of the container into the paired transfer store."
Assert-Contains "runtime stores" $shelteredStores "Transfer\(transferStore,\s*store" "container request helper must move items from the paired transfer store into the container."

Assert-Contains "character item actor ownership" $characterItemContracts "public ActorId ActorId" "character item assignments must persist actor IDs as the person identity."
Assert-Contains "character item actor ownership" $characterItemContracts "Assign\(\s*ActorId actorId,\s*IItemStore source" "assignment service must expose actor-first assignment APIs."
Assert-Contains "character item actor ownership" $shelteredCharacterItems "Assign\(\s*ActorId actorId,\s*IItemStore source" "ShelteredCharacterItems facade must expose actor-first assignment APIs."
Assert-Contains "character item actor ownership" $characterItemAssignments "ShelteredActors\.FamilyMemberActorId\(id\)" "FamilyMember convenience APIs must resolve identity through ShelteredActors."
Assert-Contains "character item actor ownership" $characterItemAssignments "ShelteredActors\.Instance\.Ensure\(new ActorCreateRequest" "assignment tracking must ensure identities live in the actor system."
Assert-Contains "character item actor persistence" $characterItemAssignments 'data\.SaveLoad\("actorKind"' "assignment persistence must save actor kind."
Assert-Contains "character item actor persistence" $characterItemAssignments 'data\.SaveLoad\("actorLocalId"' "assignment persistence must save actor local ID."
Assert-Contains "character item actor persistence" $characterItemAssignments 'data\.SaveLoad\("actorDomain"' "assignment persistence must save actor domain."
Assert-NotContains "character item actor ownership" $characterItemContracts "MemberKey" "new character assignment API must not expose separate member keys."
Assert-NotContains "character item actor ownership" $characterItemAssignments "BuildMemberKey|family\.name\.|family\.instance\." "assignment tracking must not maintain a separate member-key identity path."

Assert-Contains "runtime cooking station" $shelteredCooking "ResolveObjectId\(registration,\s*context\)" "cooking station context must preserve object panel ObjectId instead of falling back to registration metadata."
Assert-Contains "runtime cooking station" $shelteredCooking "RollbackIngredients\(ingredientStore,\s*consumed\)" "cooking crafts must roll back consumed ingredients when output insertion fails."
Assert-Contains "runtime cooking station" $cookingContracts "public CookingStationJobOptions JobOptions" "cooking station requests and registrations must expose timed job options."
Assert-Contains "runtime cooking station" $cookingContracts "public Action<CookingCraftContext> OnCraftQueued" "cooking station API must let mods react when a timed job is queued."
Assert-Contains "runtime cooking station" $shelteredCooking "QueueCraftJob\(recipe,\s*request,\s*ingredientStore,\s*outputStore,\s*context\)" "cooking station crafts with job options must queue a timed work job before applying output."
Assert-Contains "runtime cooking station" $shelteredCooking "CompleteQueuedCraft" "queued cooking jobs must apply recipes only on job completion."
Assert-Contains "runtime cooking station" $shelteredCooking "FindIdleWorker" "cooking stations must provide default idle worker selection for automatic jobs."
Assert-Contains "runtime timed work job" $runtimeTimedWorkJob "class RuntimeTimedWorkJob\s*:\s*Job" "timed workstation work must run through the vanilla Job queue."
Assert-Contains "runtime timed work job" $runtimeTimedWorkJob "InteractionManager\.Instance\.SetInteractionProgress" "timed workstation jobs must surface progress through the vanilla interaction progress UI."

Assert-Contains "player queue facade" $shelteredQueues "public static event Action<PlayerQueueChangedEventArgs> QueueChanged" "ShelteredQueues must expose queue change notifications."

# === Scenario reference index (Find Usages / safe rename / reference-aware delete) ===
$scenarioReferenceIndex = Read-RepoFile "ShelteredScenarioEditor\Domain\Validation\ScenarioReferenceIndex.cs"
$scenarioStoryAuthoring = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioStoryAuthoringService.cs"
$scenarioStoryAuthoringTyped = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioStoryAuthoringService.Typed.cs"
$scenarioStoryAuthoringAll = $scenarioStoryAuthoring + $scenarioStoryAuthoringTyped
$scenarioCharacterLinks = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryCharacterActorLinkSectionBuilder.cs"
$scenarioQuestContent = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioQuestAuthoringContentBuilder.cs"
$scenarioScriptView = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryScriptViewBuilder.cs"
$scenarioStageDisclosure = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryStageDisclosure.cs"

Assert-Contains "scenario reference index" $scenarioReferenceIndex "enum ScenarioReferenceTargetKind\s*\{\s*Stage.*IntercomStep.*StoryCharacter.*Milestone" "reference index must classify usages by target kind (stage, intercom step, story character, milestone)."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "public static List<ScenarioReferenceUsage> Collect\(ScenarioDefinition definition\)" "reference index must expose a single-pass collector over the definition."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "public static List<ScenarioReferenceUsage> FindUsages\(ScenarioDefinition definition,\s*ScenarioReferenceTargetKind kind,\s*string id,\s*int ownerStageScope\)" "reference index must expose stage-scoped usage lookup for stage-local intercom ids."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "public static int RedirectReferences\(ScenarioDefinition definition,\s*ScenarioReferenceTargetKind kind,\s*string oldId,\s*string newId,\s*int ownerStageScope\)" "reference index must repoint every matching reference for safe rename and return the count."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "public static string Summarize\(int count\)" "reference index must produce a plain-language usage summary."
# Representative sample of each reference kind is collected.
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.Stage.*unanswered-call route" "index must collect stage unanswered-call routes as stage references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.Stage.*next-stage change" "index must collect intercom stage-change targets as stage references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.IntercomStep.*next-step route" "index must collect intercom next/alternate routes as intercom-step references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.IntercomStep.*response option.*route" "index must collect dialogue option routes as intercom-step references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.StoryCharacter.*stage cast" "index must collect stage cast as story-character references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.StoryCharacter.*dialogue line.*speaker" "index must collect dialogue speakers as story-character references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.StoryCharacter.*recruit list" "index must collect recruit lists as story-character references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.StoryCharacter.*participant slot" "index must collect conversation participants as story-character references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.Milestone.*milestone check" "index must collect milestone checks as milestone references."
Assert-Contains "scenario reference index" $scenarioReferenceIndex "ScenarioReferenceTargetKind\.Milestone.*prerequisite milestone" "index must collect selection prerequisite milestones as milestone references."

# Safe rename atomically updates references through the index and participates in undo.
Assert-Contains "scenario safe rename" $scenarioStoryAuthoringAll "RecordUndo\(session,\s*""Rename story stage""\).*stage\.Id = newId;.*ScenarioReferenceIndex\.RedirectReferences\(definition,\s*ScenarioReferenceTargetKind\.Stage,\s*oldId,\s*newId" "stage rename must record undo then move the id and every stage reference atomically."
Assert-Contains "scenario safe rename" $scenarioStoryAuthoringTyped "RecordUndo\(session,\s*""Rename intercom step""\).*scene\.Id = command\.Value;.*ScenarioReferenceIndex\.RedirectReferences\(definition,\s*ScenarioReferenceTargetKind\.IntercomStep,\s*oldId,\s*command\.Value,\s*command\.PrimaryIndex\)" "intercom rename must record undo and repoint stage-scoped intercom references."
Assert-Contains "scenario safe rename" $scenarioStoryAuthoringAll "ValidateStageRename\(flow,\s*stageIndex,\s*newId,\s*out reason\)" "stage rename must validate the new id (unique, non-empty, format) before applying."

# Reference-aware delete blocks and reports usages through the index.
Assert-Contains "scenario delete guard" $scenarioStoryAuthoringAll "ScenarioReferenceIndex\.FindUsages\(definition,\s*ScenarioReferenceTargetKind\.Stage,\s*stageId\)" "stage delete guard must count references through the shared index."
Assert-Contains "scenario delete guard" $scenarioStoryAuthoringAll "ScenarioReferenceIndex\.FindUsages\(definition,\s*ScenarioReferenceTargetKind\.StoryCharacter,\s*characterId\)" "character delete guard must count references through the shared index."
Assert-Contains "scenario delete guard" $scenarioStoryAuthoringTyped "RecordUndo\(session,\s*""Remove story stage""\)" "stage delete must participate in undo."
Assert-Contains "scenario delete guard" $scenarioStoryAuthoringAll "RecordUndo\(session,\s*""Remove story character""\)" "character delete must participate in undo."

# Find Usages UI affordance reuses the navigation seam.
Assert-Contains "scenario find usages ui" $scenarioCharacterLinks "internal static void AppendUsages\(" "a shared Find Usages affordance must exist for editor surfaces."
Assert-Contains "scenario find usages ui" $scenarioCharacterLinks "ScenarioReferenceIndex\.Summarize\(usages\.Count\)" "Find Usages affordance must show a plain-language 'Used in N places' summary."
Assert-Contains "scenario find usages ui" $scenarioCharacterLinks "FocusedStoryCommand\.OpenStage\(usage\.NavStageIndex\)" "clicking a usage must navigate via the typed focused-editor open-stage seam."
Assert-Contains "scenario find usages ui" $scenarioCharacterLinks "AppendUsages\(items,\s*definition,\s*ScenarioReferenceTargetKind\.StoryCharacter,\s*character\.CharacterId" "story character editor must show its usages."
Assert-Contains "scenario find usages ui" $scenarioQuestContent "AppendUsages\(items,\s*definition,\s*ScenarioReferenceTargetKind\.Stage,\s*stage\.Id" "story stage inspector must show its usages."

# STORYUX: script read view builds speaker/line/reply/route rows and jumps to the focused editor.
Assert-Contains "story script view" $scenarioScriptView "internal static class ScenarioStoryScriptViewBuilder" "a stage-scoped script-view builder must exist."
Assert-Contains "story script view" $scenarioScriptView "public static ScenarioAuthoringInspectorSection BuildStageScript\(ScenarioDefinition definition,\s*ScenarioFlowStageDefinition stage,\s*int stageIndex\)" "script view must build a read-only section for one stage."
Assert-Contains "story script view" $scenarioScriptView "public static string DescribeOptionRoute\(ScenarioFlowStageDefinition stage,\s*ScenarioDialogueOptionDefinition option\)" "script view must phrase where a player reply leads."
Assert-Contains "story script view" $scenarioScriptView "Ends the conversation" "an empty reply route must read as ending the conversation."
Assert-Contains "story script view" $scenarioScriptView "Continues to " "a reply pointing at another scene must read as continuing to it."
Assert-Contains "story script view" $scenarioScriptView "Starts stage " "a stage-change outcome must read as starting the target stage."
Assert-Contains "story script view" $scenarioScriptView "ScenarioCastPortraitResolver\.Resolve\(candidate\.Member\)" "script view must resolve a speaker portrait through the cast portrait resolver when available."
Assert-Contains "story script view" $scenarioScriptView "FocusedStoryCommand\.OpenStage\(stageIndex\)" "each script line must offer an Edit affordance that opens the focused stage editor."

# STORYUX: progressive-disclosure rule is a testable pure helper wired into the story page.
Assert-Contains "story stage disclosure" $scenarioStageDisclosure "public static bool HasBasicDialogue\(ScenarioFlowStageDefinition stage\)" "disclosure must decide whether a stage has basic dialogue content."
Assert-Contains "story stage disclosure" $scenarioStageDisclosure "public static bool ShouldRevealAdvancedRouting\(ScenarioFlowStageDefinition stage\)" "disclosure must gate advanced routing behind basic dialogue content."
Assert-Contains "story stage disclosure wiring" $scenarioQuestContent "ScenarioStoryScriptViewBuilder\.BuildStageScript\(definition, stage, index\)" "the story page must render the script read view per stage."
Assert-Contains "story stage disclosure wiring" $scenarioQuestContent "ScenarioStoryStageDisclosure\.ShouldRevealAdvancedRouting\(stage\)" "the story page must hide advanced routing until basic dialogue exists."

# === STORYGRAPH: primary visual story map (graph model + deterministic layout + renderer) ===
$scenarioStoryGraphModel = Read-RepoFile "ShelteredScenarioEditor\Domain\Story\ScenarioStoryGraphModel.cs"
$scenarioStoryGraphBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioStoryGraphBuilder.cs"
$scenarioStoryMapRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellStoryMapImguiRenderer.cs"

# Model shape: stage vs terminal nodes, problem status, edges, and layout positions.
Assert-Contains "story graph model" $scenarioStoryGraphModel "enum ScenarioStoryGraphNodeKind\s*\{\s*Stage.*Terminal" "the graph model must distinguish primary stage nodes from terminal outcome leaves."
Assert-Contains "story graph model" $scenarioStoryGraphModel "enum ScenarioStoryGraphNodeStatus\s*\{\s*Ok.*Unreachable.*Broken" "nodes must carry the shared flow problems (unreachable / broken)."
Assert-Contains "story graph model" $scenarioStoryGraphModel "class ScenarioStoryGraphEdge" "the model must expose route edges between nodes."
Assert-Contains "story graph model" $scenarioStoryGraphModel "class ScenarioStoryGraphModel" "the model must expose the whole graph (nodes, edges, canvas size)."
Assert-Contains "story graph model" $scenarioStoryGraphModel "float X" "layout must record a deterministic X position per node."
Assert-Contains "story graph model" $scenarioStoryGraphModel "float Y" "layout must record a deterministic Y position per node."

# Builder reuses the shared traversal logic instead of writing a third walker.
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "internal static class ScenarioStoryGraphBuilder" "a story graph model builder must exist."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "public static ScenarioStoryGraphModel Build\(ScenarioDefinition definition, ScenarioStoryFlowIssue\[\] issues\)" "the builder must accept the shared analyzer issues (or run them itself) to build the model."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ShelteredScenarioAuthoring\.AnalyzeStoryFlow\(definition\)" "problems and reachability must come through the canonical story-flow facade, not a new walker."
Assert-Contains "story flow facade" $scenarioAuthoringFacade "AnalyzeStoryFlow\(ScenarioDefinition definition\).*new ScenarioStoryFlowValidationAnalyzer\(\)\.Analyze\(definition\)" "the public authoring facade must delegate to ShelteredAPI's canonical story-flow analyzer."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ScenarioReferenceIndex\.Collect\(definition\)" "stage-to-stage route edges must come from the shared reference index (Find Usages)."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ScenarioReferenceTargetKind\.Stage" "edges must be built from stage-target references (unanswered routes and stage changes)."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ScenarioStoryScriptViewBuilder\.DescribeStepEnding" "hover tooltips must reuse the STORYUX route phrasing."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "FocusedStoryCommand navCommand = FocusedStoryCommand\.OpenStage\(i\).*NavigationCommand = navCommand" "clicking a stage node must navigate through the shared typed open-stage seam."

# Terminal outcome leaves.
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "Ends conversation" "dead-end stages must produce an 'ends conversation' terminal leaf."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "Recruits survivor" "recruiting stages must produce a recruit terminal leaf."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "Ends scenario" "scenario-completing stages must produce an end-scenario terminal leaf."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ScenarioStoryGraphNodeStatus\.Unreachable" "unreachable stages must be flagged on their node status."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "ScenarioStoryGraphEdgeStatus\.Broken" "routes to missing stages must be flagged as broken edges."

# Deterministic storyboard layout (stage row, owner-aligned outcome leaves, capped node count).
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "MaxStageNodes = 50" "the layout must cap the node count for readability."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "LayoutStoryboard" "the graph must use the deterministic storyboard grid layout."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "PlaceStageNode\(stage, i\)" "stages must be placed left-to-right in flow order."
Assert-Contains "story graph builder" $scenarioStoryGraphBuilder "StageCardWidth - TerminalCardWidth" "terminal outcomes must be centered under their owning stage."

# Wiring: the story page publishes a 'story_map' section carrying the model.
Assert-Contains "story map wiring" $scenarioQuestContent "ScenarioStoryGraphBuilder\.Build\(definition, storyIssues\)" "the story page must build the story map model from the shared analyzer issues."
Assert-Contains "story map wiring" $scenarioQuestContent "Id = ""story_map""" "the story map must render as a dedicated 'story_map' section."
Assert-Contains "story map wiring" $scenarioQuestContent "StoryMap = model" "the section must carry the built story graph model for the renderer."

# Renderer draws the visual map: detects the section, draws clipped orthogonal edges and a legend.
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "IsStoryMapSection" "the renderer must detect the story map section by id."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "DrawStoryMapSection" "the renderer must draw the story map surface."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "DrawStoryMapOrthogonalRoute" "edges must be routed through horizontal and vertical segments."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "GUI\.BeginGroup\(viewport\)" "the story canvas must clip every route to its viewport."
Assert-NotContains "story map renderer" $scenarioStoryMapRenderer "RotateAroundPivot" "the graph drawer must not rotate IMGUI clip space for route segments."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "DrawStoryMapLegend" "the map must show a legend."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "!N = validation issues" "the issue badge count must be explained in the legend."
Assert-Contains "story map renderer" $scenarioStoryMapRenderer "node\.NavigationCommand != null.*_backend\.ExecuteCommand\(node\.NavigationCommand\)" "clicking a node must execute its typed navigation command."

# === TIMELINE VISUALS: revision-cached rich day tracks and interaction-only zoom tween ===
$timelineRibbonRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellTimelineRibbonImguiRenderer.cs"
$timelineTrackRenderer = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering\ScenarioAuthoringShellTimelineImguiRenderer.cs"
$timelineRibbonBuilder = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioDayTimelineRibbonViewModelBuilder.cs"
Assert-Contains "timeline ribbon visuals" $timelineRibbonRenderer "TimelineRibbonZoomDuration = 0\.15f" "ribbon wheel zoom must interpolate over 150 ms."
Assert-Contains "timeline ribbon title bounds" $timelineRibbonRenderer 'ShortenToFit\(workspaceTitle, labelRect\.width, _timelineRibbonTitleStyle\).*_timelineRibbonTitleStyle\.wordWrap = false' "workspace titles must remain on one clipped, measured line inside the ribbon label column."
Assert-Contains "timeline ribbon visuals" $timelineRibbonRenderer "DrawTimelineRibbonDensity" "ribbon days must encode authored event density."
Assert-Contains "timeline ribbon visuals" $timelineRibbonRenderer "DrawTimelineRibbonMarkerGlyph.*ResolveTimelineIconRole" "ribbon markers must use the shared timeline domain icon mapping."
Assert-Contains "timeline ribbon visuals" $timelineRibbonRenderer "_timelineRibbonChapterStyle" "chapter flags must expose their stage label at close zoom."
Assert-Contains "timeline ribbon hover" $timelineRibbonBuilder "BuildDayHoverAction" "ribbon day cells must publish cached rich-hover summaries."
Assert-Contains "timeline page cache" $timelineTrackRenderer "_timelineTrackCachedRevisionToken" "Timeline page geometry must share the ribbon's definition/revision cache token."
Assert-Contains "timeline page cache" $timelineTrackRenderer "RebindTimelineTrackActions" "cached Timeline geometry must rebind current semantic actions without reparsing layout metadata."
Assert-Contains "timeline page visuals" $timelineTrackRenderer "TimelineTrackZoomDuration = 0\.15f" "Timeline page wheel zoom must interpolate over 150 ms."
Assert-Contains "timeline page visuals" $timelineTrackRenderer "ResolveTimelineIconRole" "Timeline page chips must use shared domain iconography."
Assert-Contains "timeline page hover" $timelineTrackRenderer "RegisterRichHoverHelpSource\(rect, day\.Action\)" "Timeline page day cells must provide rich hover previews."

# STORYUX: humane story-character labels replace the 'Display name 1' debug steppers.
Assert-Contains "story character labels" $scenarioCharacterLinks "EditableProperty\(""Display name"","  "the display-name field must use plain creator language, not a numbered stepper."
Assert-Contains "story character labels" $scenarioCharacterLinks "Vanilla preset \(optional\)" "optional vanilla preset must be labelled as optional."
Assert-Contains "story character labels" $scenarioCharacterLinks "Advanced: internal id" "the raw CharacterId must move to a secondary Advanced row."
Assert-NotContains "story character labels" $scenarioCharacterLinks "EditableProperty\(""Display name "" \+" "numbered 'Display name N' debug labels must be gone."

# ASSETINV: inventory is export-seam-backed, actionable, undoable, and provenance-aware.
Assert-Contains "asset inventory export parity" $scenarioAssetInventory 'ScenarioPackagePlanner\.CollectAssetPaths\(definition\)' "asset inventory must reuse the package preview's referenced-asset enumeration."
Assert-Contains "asset inventory problem states" $scenarioAssetInventory 'ScenarioAssetInventoryState\.Missing.*ScenarioAssetInventoryState\.Orphan' "inventory must classify referenced-absent and unreferenced-present files."
Assert-Contains "asset inventory relink" $scenarioAssetInventoryMutations 'RecordVisualChange\(definition, "Relink missing asset.*ReplaceAllReferences\(definition, missingPath, newRelativePath\)' "relink must record one undo point before updating every matching reference."
Assert-Contains "asset inventory provenance README" $scenarioPackagePlan 'ASSET CREDITS' "asset credits must feed README generation."
Assert-Contains "asset inventory provenance manifest" $scenarioPackagePlan 'writer\.WriteStartElement\("AssetCredits"\)' "asset credits must feed manifest generation."
Assert-Contains "asset inventory size awareness" $scenarioAssetInventoryContent 'Payload warning threshold.*25 MB.*over 2048 px on either side or 2 MB' "inventory must state payload and per-texture warning thresholds in creator language."
Assert-Contains "asset inventory fixture contracts" $scenarioAssetInventoryVerification 'CollectAssetPaths.*ScenarioAssetInventoryState\.Missing.*ScenarioAssetInventoryState\.Orphan.*RelinkMissing.*history\.Undo.*AssetCredits.*ManifestFileName.*ReadmeFileName' "fixture verification must cover export parity, problem states, undoable relink, and provenance output."
Assert-Contains "player queue facade" $shelteredQueues "GetPlayerQueue\(ActorId owner\).*SnapshotQueue\(ActorId owner\).*RestoreQueue\(PlayerQueueSnapshot snapshot\)" "ShelteredQueues must expose actor-first query, snapshot, and restore operations."
Assert-Contains "player queue identities" $playerQueueContracts "public ActorId ActorId.*CloneActorId" "queue-owner identity must return copied actor identities."
Assert-Contains "player queue DTO boundary" $playerQueueContracts "No live Job, Obj_Base, or FamilyMember reference is exposed" "queue entries must document their detached runtime boundary."
Assert-NotContains "player queue DTO boundary" $playerQueueContracts "public\s+(Job|JobQueue|FamilyMember|Obj_Base)\s" "public queue DTOs must not expose mutable vanilla runtime objects."
Assert-NotContains "player queue capacity policy" ($playerQueueContracts + $shelteredQueues + $playerQueueRuntime) "SetPlayerQueueCapacity" "ShelteredAPI must not publish mod-specific player queue capacity mutation."
Assert-Contains "player queue safe unavailable" $playerQueueRuntime "SaveManager\.instance == null.*No active save session is available" "queue lookup must return unavailable behavior without a live save session."
Assert-Contains "player queue safe restore" $playerQueueRuntime "liveCapacity != snapshot\.Capacity.*capacity policy is not changed by ShelteredAPI" "queue restore must validate rather than mutate player queue capacity."
Assert-Contains "player queue safe restore" $playerQueueRuntime "CanReplaceEmptyQueue\(member,\s*liveQueue\)" "queue restore must not replace a live non-empty player queue."
Assert-Contains "player queue safe restore" $playerQueueRuntime "IsSafelyRestorableType.*Job_GoToLocation" "queue restore must restrict reconstructed vanilla work to safe job shapes."
Assert-Contains "player queue event bridge" $playerQueuePatches "PatchPolicy\(PatchDomain\.Characters,\s*""PlayerQueueChanges"".*JobQueue.*AddJob.*JobQueue.*RemoveAt.*JobQueue.*ForceClear" "vanilla player-queue mutations must feed the facade event bridge."

# Scenario-library ownership: ShelteredAPI owns only installed runtime scenarios and
# their saves; the optional editor assembly owns drafts, authoring, and package tools.
$scenarioBookDataSource = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Selection\ScenarioBookBrowserDataSource.cs"
$scenarioModeFastHandoff = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioModeSelectionFastHandoffPatch.cs"
$scenarioSelectionPrewarmCache = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Harmony\ScenarioSelectionPanelPrewarmCache.cs"
$scenarioBookActions = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Selection\ScenarioBookBrowserActionService.cs"
$scenarioBookRenderer = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Selection\ScenarioBookBrowserRenderer.cs"
$scenarioBookPanel = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Selection\ScenarioBookBrowserPanel.cs"
$scenarioBookPrewarm = Read-RepoFile "ShelteredAPI\Scenarios\Presentation\Selection\ScenarioBookPrewarmService.cs"
$scenarioSelectionBrowserController = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Unity\ShelteredScenarioSelectionBrowserController.cs"
$shelteredDeferredPatchTriggers = Read-RepoFile "ShelteredAPI\Harmony\ShelteredDeferredPatchTriggers.cs"
$scenarioAuthoringBootstrapPatches = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Harmony\ScenarioAuthoringBootstrapPatches.cs"
$scenarioMapAuthoringPatches = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Harmony\ScenarioMapAuthoringPatches.cs"
$scenarioStorageAuthoringPatches = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Harmony\ScenarioStorageAuthoringPatches.cs"
$scenarioVanillaInteractionPatches = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Harmony\ScenarioVanillaInteractionPatches.cs"
$scenarioEditorOwnershipPatches = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Harmony\ScenarioEditorRuntimeOwnershipPatches.cs"
$scenarioAuthoringRuntimeGuards = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Unity\ScenarioAuthoringRuntimeGuards.cs"
$scenarioWorldReady = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Unity\ScenarioWorldReady.cs"
$scenarioAuthoringBootstrap = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringBootstrapService.cs"
$modManagerPanelScaffolding = Read-RepoFile "ShelteredAPI\UI\Internal\ModManager\ModManagerPanelScaffolding.cs"
$fieldManualTextureCanvas = Read-RepoFile "ShelteredAPI\UI\FieldManual\Textures\Generators\TextureCanvas.cs"
$proceduralTextureLibrary = Read-RepoFile "ShelteredAPI\UI\FieldManual\Textures\ProceduralTextureLibrary.cs"
$bookSearchBar = Read-RepoFile "ShelteredAPI\UI\FieldManual\Widgets\BookSearchBarWidget.cs"
$uiFontCache = Read-RepoFile "ShelteredAPI\UI\Compatibility\UIFontCache.cs"
$scenarioPublishExport = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioPublishExportService.cs"
$scenarioEditorProject = Read-RepoFile "ShelteredScenarioEditor\ShelteredScenarioEditor.csproj"
$shelteredApiProject = Read-RepoFile "ShelteredAPI\ShelteredAPI.csproj"
$scenarioEditorBootstrap = Read-RepoFile "ShelteredScenarioEditor\ScenarioEditorRuntimeBootstrap.cs"
$scenarioEditorRuntimeDriver = Read-RepoFile "ShelteredScenarioEditor\Infrastructure\Unity\ScenarioAuthoringRuntimeDriver.cs"
$scenarioPreviewSessionHost = Read-RepoFile "ShelteredScenarioEditor\Application\Runtime\ScenarioPreviewSessionHost.cs"
$scenarioPreviewApi = Read-RepoFile "ShelteredAPI\Scenarios\Public\ShelteredScenarioRuntime.cs"
$scenarioPreviewPublicContracts = Read-RepoFile "ShelteredAPI\Scenarios\Public\Contracts\ScenarioPreviewContracts.cs"
$scenarioPreviewSession = Read-RepoFile "ShelteredAPI\Scenarios\Application\Runtime\Preview\ScenarioPreviewSession.cs"
$scenarioPreviewContracts = $scenarioPreviewPublicContracts + $scenarioPreviewApi + $scenarioPreviewSession

Assert-Contains "editor depends on runtime API" $scenarioEditorProject '<ProjectReference Include="\.\.\\ShelteredAPI\\ShelteredAPI\.csproj"' "the optional editor must consume ShelteredAPI through a one-way project reference."
Assert-NotContains "runtime API independent of editor" $shelteredApiProject 'ShelteredScenarioEditor|ScenarioAuthoringDraftRepository|ScenarioPackageImportService' "ShelteredAPI must compile and run without an editor project reference or editor-owned source."
Assert-NotContains "installed browser excludes editor workflows" ($scenarioBookPanel + $scenarioBookDataSource + $scenarioBookActions + $scenarioBookRenderer) 'ScenarioAuthoring|DraftMetadata|PackageImport|DraftWorkshop|DuplicateDraft|Install Downloads' "the ShelteredAPI scenario book must remain an installed-runtime browser, not an authoring facade."
Assert-Contains "editor owns draft repository" $scenarioDraftRepository 'class ScenarioAuthoringDraftRepository.*DraftStorageScenarioId\s*=\s*"ScenarioAuthoringDrafts".*CreateDraft\(ScenarioBaseGameMode baseMode\).*ListAll\(' "draft creation and discovery must stay inside ShelteredScenarioEditor."
Assert-Contains "coarse preview session contract" ($scenarioPreviewContracts + $scenarioPreviewApi) 'interface IScenarioPreviewSession\s*:\s*IDisposable.*StartResult.*Refresh\(ScenarioDefinition definition, ScenarioPreviewRefreshScope scope\).*RestartWorld\(ScenarioWorldLaunchRequest request, out string error\).*CaptureRuntimeState\(\).*SetExecutionLogging\(bool enabled\).*CaptureExecutionLog\(int maximumEntries\).*TryFireRuntimeElement\(string elementId, out string message\).*TryGetMinutesUntilNextAuthoredEvent\(int maximumMinutes, out int minutes\).*NotifyGameTimeChanged\(\)' "the editor/runtime boundary must be one disposable, typed preview-session lifetime."
Assert-NotContains "preview session rejects generic command bus" ($scenarioPreviewContracts + $scenarioPreviewApi) 'ScenarioPreviewOperationKind|ScenarioPreviewOperationRequest|ScenarioPreviewOperationResult|TryExecute\(' "the preview API must not expose a generic command bus that hides its dependencies and lifecycle."
Assert-NotContains "preview session rejects aggregate snapshots" ($scenarioPreviewContracts + $scenarioPreviewApi) 'ScenarioPreviewSnapshotContent|ScenarioPreviewSnapshotScope|ScenarioPreviewSnapshot|ScenarioLoadedSpriteSnapshot' "runtime state and execution-log reads must stay typed while loaded-sprite enumeration remains editor-owned."
Assert-Contains "editor owns preview lifetime" $scenarioPreviewSessionHost 'IScenarioPreviewSession _current.*ShelteredScenarioRuntime\.BeginPreview.*_current\.Refresh.*current\.Dispose\(\)' "the editor host must own and dispose the API preview session instead of exposing fine-grained editor facades."
Assert-Contains "editor bootstrap creates an entry runtime" ($scenarioEditorBootstrap + $scenarioEditorRuntimeDriver) 'ScenarioAuthoringRuntimeDriver\.EnsureCreated\(\)' "enabled editor bootstrap must create the editor-owned entry/runtime driver so drafts remain reachable after removal from the API browser."

Assert-Contains "export existing info helper" $scenarioPublishExport "internal static bool TryGetExistingExportInfo\(string scenarioId, string displayName, out string exportRoot, out DateTime lastWriteUtc\)" "export service must expose a session-free last-export probe reusing the export path convention."
Assert-Contains "draft slot path helper" $scenarioDraftRepository "internal static string GetDraftScenarioFilePath\(int slot\)" "draft repository must resolve a draft's scenario.xml by slot without enumerating all drafts."
Assert-Contains "draft durable delete transaction" $scenarioDraftRepository "Directory\.Move\(source, deletedPath\).*Directory\.Delete\(deletedPath, true\)" "confirmed draft deletion must quarantine then purge the owned draft folder."
Assert-Contains "draft delete slot boundary" $scenarioDraftRepository "string\.Equals\(parent, root.*name\.StartsWith\(" "draft deletion must only mutate direct Slot_N children of the draft root."
Assert-Contains "draft delete virtual-save boundary" $scenarioDraftRepository "saveEntry\.absoluteSlot != slot" "draft deletion must refuse a mismatched virtual save entry."
Assert-Contains "draft delete catalog authority" $scenarioDraftRepository "definition folder is the catalog authority.*return draftDeleted;" "a durably removed draft folder must complete deletion even when optional virtual-save cleanup reports failure."
Assert-Contains "draft delete executable contract" $scenarioVerification "VerifyDraftDeleteDurability.*scenario\.xml\.bak.*autosave\.xml.*Slot_23.*Fresh draft catalog scan" "framework verification must prove durable draft deletion removes backups/history, preserves unrelated slots, and survives a fresh catalog scan."

Assert-Contains "installed custom scenario library" $scenarioBookDataSource "entry\.Source == ScenarioCatalogSource\.Modded.*entry\.Source == ScenarioCatalogSource\.Vanilla.*entry\.BaseGameMode != ScenarioBaseGameMode\.Survival" "the installed runtime library must include modded scenarios plus Surrounded/Stasis unlimited archives while excluding stock Survival."
Assert-Contains "stock vanilla scenario exclusion" $scenarioBookDataSource "entry\.Source == ScenarioCatalogSource\.Vanilla\s*&& entry\.BaseGameMode != ScenarioBaseGameMode\.Survival" "the custom library must not duplicate the stock vanilla Survival scenario window."
Assert-Contains "modded catalog ownership" $scenarioBookDataSource 'entry\.Source == ScenarioCatalogSource\.Modded' "modded scenarios must remain the authored entries in the installed runtime library."
Assert-Contains "modded save ownership" $scenarioBookDataSource 'Kind = isUnlimitedArchive \? ScenarioBookRowKind\.OpenScenarioSaves : ScenarioBookRowKind\.Scenario.*"Create a new scenario-owned save for this scenario\."' "non-vanilla scenarios must remain playable entries whose saves are owned by their scenario id."
Assert-Contains "custom library keeps vanilla rows archive-only" $scenarioBookDataSource "isUnlimitedArchive \? ScenarioBookRowKind\.OpenScenarioSaves : ScenarioBookRowKind\.Scenario" "vanilla catalog entries in the custom library must open unlimited-save archives instead of duplicating stock scenario cards."
Assert-Contains "custom grouped paths exclude vanilla rows" $scenarioBookDataSource "entry != null && entry\.Source == ScenarioCatalogSource\.Modded && entry\.BaseGameMode == mode" "base-mode category views must contain authored/modded scenarios only, never stock vanilla rows."
Assert-NotContains "library root has no redundant self-navigation row" $scenarioBookDataSource 'AddTypeRow\(rows, ScenarioBookType\.Published' "the root library already renders installed scenarios and must not spend a third tool row navigating to itself."
Assert-Contains "unlimited scenario archive routes" $scenarioBookDataSource 'Kind = isUnlimitedArchive \? ScenarioBookRowKind\.OpenScenarioSaves.*entry\.BaseGameMode\.ToString\(\) \+ " - Unlimited Saves"' "the custom scenario library must expose dedicated Surrounded and Stasis unlimited-save archives without restoring vanilla scenario cards."
Assert-Contains "unlimited scenario archive separation copy" $scenarioBookDataSource "unlimited saves are separate from the vanilla scenario window and its normal scenario save.*without replacing the vanilla scenario save" "the unlimited archive must explain that it does not own or replace the stock vanilla scenario save."
Assert-NotContains "unlimited archive excludes physical vanilla save" $scenarioSaveLibrary "ListUnlimitedBuiltInScenarioSaves\(string storageScenarioId\).*TryReadVanillaScenarioSave" "the unlimited scenario archive must not prepend the physical vanilla scenario save."
Assert-Contains "unlimited saves reserve the stock slot" $scenarioSaveLibrary "Math\.Max\(2, ListUnlimitedBuiltInScenarioSaves\(storageScenarioId\)\.Length \+ 1\)" "unlimited scenario storage must never allocate the stock vanilla scenario slot."
Assert-Contains "vanilla scenario paging controls hidden" $pagingManager "showPaging = browsingSnapshots \|\| scope\.IsStandard.*ui\.prev\.SetActive\(showPaging\).*ui\.next\.SetActive\(showPaging\).*ui\.label\.gameObject\.SetActive\(showPaging\).*!scope\.IsStandard" "stock scenario panels must reuse the existing standard-scope distinction to hide expanded paging while retaining explicit snapshot browsing."
Assert-Contains "save delete column spacing" $scenarioBookRenderer "new Vector3\(197f, 20f, 0f\), 32, 22, 10" "deletable save rows must keep the Del button clear of the RESULT column."
Assert-Contains "unlimited archive dossier title" $scenarioBookRenderer 'scenario\.IsVanilla.*title = "Unlimited " \+ title \+ " Saves"' "the archive dossier must identify itself as unlimited instead of looking like the stock vanilla scenario."
Assert-Contains "unlimited archive dossier separation copy" $scenarioBookRenderer "The stock vanilla scenario save stays in the vanilla window" "the archive dossier must state where the physical vanilla save remains."
Assert-Contains "custom scenario hub stays at bottom of first page" $scenarioSelectionBrowserController "Vector3 sourcePosition = source\.transform\.localPosition;.*float footerButtonY = Mathf\.Min\(sourcePosition\.y - 84f, -100f\).*float footerCenterY = Mathf\.Min\(footerButtonY - 82f, -190f\).*sourcePosition\.x.*footerCenterY" "the Custom Scenarios hub must remain in the historical footer-center row below the last vanilla scenario and its summary text."
Assert-Contains "custom scenario hub hides cloned summary labels" $scenarioSelectionBrowserController "UILabel primary = null;.*label\.width > bestWidth.*label\.enabled = label == primary;.*label\.text = label == primary \? HubLabel : string\.Empty" "the cloned hub must render one widest primary label and clear inherited duplicate summary labels."
Assert-Contains "custom scenario hub centers its label" $scenarioSelectionBrowserController "label\.pivot = UIWidget\.Pivot\.Center;.*label\.transform\.localPosition = new Vector3\(.*0f,.*0f,.*label\.transform\.localPosition\.z\)" "the cloned hub must keep its visible label centered inside the bottom-row button face rather than inheriting the vanilla summary offset."
Assert-Contains "custom scenario hub clears selected stock summary" $scenarioSelectionBrowserController 'SetLabel\(scenarioNameLabel, HubLabel\).*Browse installed custom scenarios and their saves\. Unlimited vanilla runs are kept in separate archives\..*SetLabel\(scenarioHighScore, string\.Empty\).*stasisScoreLabelsRoot\.SetActive\(false\)' "selecting the hub must replace rather than overlap inherited vanilla scenario summary and score labels."
Assert-Contains "modal button centers" $nguiModalPrimitives 'background\.pivot = UIWidget\.Pivot\.Center;.*label\.pivot = UIWidget\.Pivot\.Center;.*label\.transform\.localPosition = Vector3\.zero;' "shared modal buttons must restore caption position after NGUI font sizing so the face and text share the same visual center."
Assert-Contains "condense prompt centers checkbox" $condensePromptDialog 'checkboxBg\.GetComponent<UITexture>\(\)\.pivot = UIWidget\.Pivot\.Center;.*checkmark\.pivot = UIWidget\.Pivot\.Center;.*checkboxLabel\.pivot = UIWidget\.Pivot\.Left;' "the organize-save prompt checkbox controls must use explicit pivots so they do not drift toward the bottom-right."

Assert-Contains "two-page library spread" $scenarioBookRenderer "BuildLibrarySpread\(spread, selectedScenario, playStats, rows, pageIndex, select\).*BuildLibraryWelcome\(spread\).*BuildLibraryDetails\(spread, selectedScenario, playStats, select\)" "the entry view must keep the scenario list left and selection details right in one spread."
Assert-Contains "library local paging" $scenarioBookRenderer "BuildLibraryPageControls\(spread, pageIndex, pageCount\).*ScenarioBookBrowserPanel\.LibraryRowsPerPage" "only the dense scenario-list region may expose entry paging."
Assert-Contains "library page preparation keeps controls" $scenarioBookRenderer "BuildPreparedPage\([\s\S]*?pageCount,[\s\S]*?view == ScenarioBookBrowserViewKind\.Types[\s\S]*?BuildLibraryPageControls\(library, pageIndex, pageCount\)" "prepared library pages must retain their local pager controls when the page swap uses the warm cache."
Assert-NotContains "library page swaps use prepared pages" $scenarioBookPanel "pageCount <= 1 \|\| _view == ScenarioBookBrowserViewKind\.Types" "library pagination must prebuild adjacent pages instead of rebuilding the visible NGUI spread on every page turn."
Assert-Contains "library layout scales from book metrics" $scenarioBookRenderer "ReferenceContentWidth = 1080f.*ReferenceContentHeight = 490f.*content\.width / ReferenceContentWidth.*content\.height / ReferenceContentHeight" "library typography and row metrics must scale from the book content rectangle."
Assert-Contains "library sections are dynamically separated" $scenarioBookRenderer 'Math\.Max\(1, tools\.Count\).*LibraryToolRowHeight.*INSTALLED CUSTOM SCENARIOS.*UNLIMITED VANILLA SAVE ARCHIVES' "library section positions must derive from rendered mode-row count and keep installed scenarios separate from unlimited vanilla archives."
Assert-Contains "compact library text keeps readable contrast" $scenarioBookRenderer 'LibraryFont\(14\), _chrome\.Palette\.GraphitePencil.*LibraryFont\(13\), _chrome\.Palette\.GraphitePencil' "compact row descriptions must remain dark and legible over textured paper."
Assert-Contains "library page size fits separated sections" $scenarioBookPanel 'LibraryRowsPerPage = 4' "library pagination must leave vertical room for mode, installed-scenario, and unlimited-archive section headings."
Assert-Contains "library uses full searchable viewport" $scenarioBookRenderer "ContentRectLocal\.height - SearchReservedHeight.*_pagedList\.AddRow\(spread, Mathf\.RoundToInt\(viewportHeight\)\)" "the library spread must occupy the full book viewport below search."
Assert-Contains "library details actions" $scenarioBookRenderer "Kind = ScenarioBookRowKind\.StartScenario.*Kind = ScenarioBookRowKind\.OpenScenarioSaves" "selected scenario details must expose the existing play and save-archive routes."
Assert-Contains "library action hover contrast" $scenarioBookRenderer "AttachLibraryActionHover.*StartCardHover.*KeycapInk.*Color\.white.*Palette\.Brass" "dark and light library actions must retain contrasting text and edge colors while hovered."
Assert-Contains "library harness row contract" $scenarioBookRenderer "ScenarioBookRow_Tool_.*ScenarioBookRow_Library_.*ScenarioBookRow_Detail_" "tool rows, scenario rows, and right-page detail facts must remain visible to the scenario-book row harness."
Assert-Contains "back-only scenario book footer" $scenarioBookRenderer 'ScenarioBookBack.*new Vector3\(0f, bottomY, 0f\).*library \? 0f : -460f' "the scenario book footer must expose one Back control, centered at the library root and clear of the nested-view pager."
Assert-NotContains "no scenario book close footer" $scenarioBookRenderer 'ScenarioBookClose|"Close"' "the scenario book must not expose a second Close footer control."
Assert-Contains "library fact action spacing" $scenarioBookRenderer "factLineHeight = Math\.Max.*factLineSpacing = factLineHeight.*playY = y - \(factLineHeight \* 0\.5f\) - actionGap" "library actions must be placed from the enlarged fact metrics instead of stale absolute coordinates."
Assert-Contains "library selection stays in place" $scenarioBookPanel "if \(_view == ScenarioBookBrowserViewKind\.Types\).*BeginSaveRowsRefreshAsync\(scenario\).*RenderCurrentView\(false\)" "clicking a library scenario must update details without navigating away or flipping the book."
Assert-Contains "scenario book live hierarchy construction" $scenarioBookPanel "CreateOverlayRoot\(OverlayName, OverlayDepth, ""ScenarioBookBrowser_Root""\).*root\.AddComponent<ScenarioBookBrowserPanel>\(\).*browser\.PrepareVisual\(root\)" "opening the scenario book must build its live NGUI hierarchy against the current active UI root."
Assert-NotContains "no hidden scenario book hierarchy prewarm" ($scenarioBookPanel + $scenarioBookPrewarm) "_preparedInstance|TryPrepareVisual|ScenarioBookBrowser_PreparedRoot" "menu prewarm must retain only immutable textures and catalog data, never a hidden live NGUI book hierarchy."
Assert-Contains "scenario book deferred runtime graph" $scenarioBookPanel "delegate \{ return LaunchCoordinator; \}.*saveLibrary" "opening the installed scenario library must defer only its runtime launch coordinator and must not resolve the editor graph."
Assert-Contains "scenario book deferred action dependency" $scenarioBookActions "Func<ScenarioLaunchCoordinator> _launchCoordinatorFactory.*lock \(_dependencySync\).*_launchCoordinator = _launchCoordinatorFactory\(\)" "the runtime browser must initialize and publish its deferred launch coordinator under one synchronization boundary."
Assert-Contains "scenario book background catalog boundary" $scenarioBookDataSource "BeginSharedRefreshAsync\(IScenarioSelectionCatalogService catalog\).*ThreadPool\.QueueUserWorkItem.*BuildSnapshot\(catalog\).*lock \(SharedSnapshotSync\)" "installed catalog filesystem work must remain backgrounded and safely published."
Assert-Contains "scenario book background save boundary" $scenarioBookDataSource "BeginSaveRowsRefreshAsync\(ScenarioCatalogEntry entry\).*ThreadPool\.QueueUserWorkItem.*BuildSaveRowsSnapshot\(entry\).*lock \(_saveRefreshSync\)" "installed save metadata enumeration must remain backgrounded and safely published."
Assert-Contains "fast vanilla scenario-book handoff" $scenarioModeFastHandoff 'HarmonyPatch\(typeof\(GameModeSelectionPanel\), "OnScenarioModeChosen"\).*PushPanel_Delayed.*___m_tween\.tweenFactor = 0f.*___m_scenarioSelectionPanel\.OnPushed\(\).*pushDelayed\.Invoke\(manager.*updateTimeAndInput\.Invoke\(manager.*Fast scenario-book handoff completed' "choosing Scenarios from the vanilla game-mode book must synchronously use the manager's own push implementation instead of waiting on a throttled coroutine."
Assert-Contains "vanilla scenario choices skip standard save descriptions" $scenarioModeFastHandoff 'SlotSelectionPanel embeddedSlots.*scenarioPanel\.selectionPanel = null;.*pushDelayed\.Invoke.*finally.*scenarioPanel\.selectionPanel = embeddedSlots' "the stock scenario choice page must not block on or render Standard family-save descriptions before the user chooses Surrounded or Stasis."
Assert-Contains "vanilla scenario panel idle prewarm" ($scenarioSelectionPrewarmCache + $scenarioBookPrewarm) 'TryPrepare\(\).*inactiveAncestors\.Add\(current\.gameObject\).*inactiveAncestors\[i\]\.SetActive\(true\).*panel\.Initialise\(\).*inactiveAncestors\[i\]\.SetActive\(false\).*prepared vanilla scenario selection widgets.*ScenarioSelectionPanelPrewarmCache\.TryPrepare\(\)' "the expensive first vanilla scenario-panel ancestor activation and widget pass must run invisibly during existing main-menu idle prewarm."
Assert-Contains "vanilla scenario panel initialization cache" $scenarioSelectionPrewarmCache 'HarmonyPatch\(typeof\(BasePanel\), "Initialise"\).*ScenarioSelectionPanelPrewarmCache\.IsInitialized\(panel\).*___m_ui_panel = panel\.GetComponent<UIPanel>\(\).*ScenarioSelectionPanelPrewarmCache\.RememberInitialized' "a prewarmed ScenarioSelectionPanel must not repeat BasePanel's synchronous child-widget initialization on click."
Assert-Contains "vanilla scenario animation prewarm" $scenarioSelectionPrewarmCache 'panel\.Initialise\(\).*panel\.OnShow\(\).*panel\.OnHide\(false\)' "the hidden scenario-panel prewarm must retain its safe initialization and animation lifecycle pass."
Assert-NotContains "no rendered save-slot refresh reuse" $scenarioSelectionPrewarmCache 'ScenarioSelectionSaveSlotWarmRefresh|WarmingSlotPanels|ReusableSlotRefreshes|TryConsumeReusableSlotRefresh' "prewarm must not reuse rendered save-slot state that can leak Standard family labels into the stock scenario page."
Assert-NotContains "runtime API excludes editor activation" ($scenarioBookActions + $scenarioSelectionBrowserController + $shelteredDeferredPatchTriggers + $shelteredCustomScenarioPatches) 'ApplyEditorDeferred|EnsureEditorRuntime|QueueNewDraft|ScenarioAuthoringRuntimeDriver|ScenarioAuthoringInputActions' "ShelteredAPI runtime and installed-browser code must not activate or reference the optional editor."
Assert-Contains "editor deferred activation order" $scenarioEditorBootstrap "ScenarioCompositionRoot\.EnsureAuthoringInitialized\(\);.*HarmonyBootstrap\.ApplyDeferredPatchGroup\(\s*PatchStartupTiming\.EditorDeferred" "the editor must compose its graph before applying its own deferred authoring patches."
Assert-Contains "editor-only boot patch deferral" $scenarioEditorOwnershipPatches '"ScenarioAuthoringGlobalUiIsolation".*StartupTiming = PatchStartupTiming\.EditorDeferred.*"ScenarioAuthoringPauseOwnership".*StartupTiming = PatchStartupTiming\.EditorDeferred.*"ScenarioAuthoringSimulationFreeze".*StartupTiming = PatchStartupTiming\.EditorDeferred' "authoring-only global UI, pause, and simulation guards must live in the editor assembly and stay off the runtime boot-critical path."
Assert-Contains "authoring transition fade readiness" $scenarioWorldReady 'LoadingScreen\.Instance\.isShowing.*ScreenFade\.instance.*ScreenFade\.instance\.IsFading\(\).*scene transition fade is still active' "authoring readiness must wait for vanilla's post-loading ScreenFade to clear before freezing the editor world."
Assert-Contains "authoring warmup remains unpaused" $scenarioAuthoringRuntimeGuards 'ShouldMaintainPausedSimulation\(\).*IsOpeningCutscenePreviewActive\(\).*IsVanillaInteractionActive\(\).*IsAuthoringPending\(\).*return false;.*IsAuthoringActive\(\) && !IsPlaytesting\(\)' "the pending world-loading shell must not freeze vanilla clock, camera, or fade warmup."
Assert-Contains "authoring world render warmup floor" $scenarioAuthoringBootstrap 'DraftReadinessFloorSeconds = 2f' "the editor must preserve Sheltered's proven two-second post-readiness render warmup before pausing the world."
Assert-Contains "scenario book cloned chrome stays opaque" $modManagerPanelScaffolding 'GetComponentsInChildren<UIPanel>\(true\).*alpha = 1f.*depth = ownerPanel\.depth' "cloned vanilla book panels must share the overlay render lane at full opacity so the backdrop cannot wash out the pages."
Assert-Contains "scenario book cloned tween finishes opaque" $modManagerPanelScaffolding 'GetComponentsInChildren<TweenAlpha>\(true\).*tween\.value = 1f' "cloning must complete the vanilla book alpha tween before behavior stripping so a sampled partial fade cannot survive in the visual template."
Assert-Contains "editor bootstrap patch deferral" $scenarioAuthoringBootstrapPatches "StartupTiming = PatchStartupTiming\.EditorDeferred" "authoring bootstrap camera and slot guards must be installed only when authoring is requested."
Assert-Contains "editor map patch deferral" $scenarioMapAuthoringPatches "StartupTiming = PatchStartupTiming\.EditorDeferred" "map authoring observation patches must be installed only when authoring is requested."
Assert-Contains "editor storage patch deferral" $scenarioStorageAuthoringPatches "StartupTiming = PatchStartupTiming\.EditorDeferred" "storage authoring reconciliation patches must be installed only when authoring is requested."
Assert-Contains "editor vanilla interaction patch deferral" $scenarioVanillaInteractionPatches "StartupTiming = PatchStartupTiming\.EditorDeferred" "vanilla interaction authoring patches must be installed only when authoring is requested."
Assert-Contains "field manual compact procedural pixels" $fieldManualTextureCanvas "Color32\[\] Pixels.*SetPixels32\(Pixels\).*Apply\(false, true\)" "book chrome generation must use the texture's native 8-bit precision and discard its immutable CPU-readable copy."
Assert-Contains "field manual immutable white texture" $proceduralTextureLibrary "Color32\[\] px = new Color32\[4\].*SetPixels32\(px\).*Apply\(false, true\)" "the shared white chrome texture must not retain a redundant readable copy."
Assert-Contains "search outside-click blur" $bookSearchBar "_evaluatePointerFocus.*_hasFocus = IsHoveredWithin\(_inputRoot\).*GetMouseButtonDown\(0\).*_evaluatePointerFocus = true" "search focus must be resolved after NGUI updates the actual clicked object so outside clicks blur reliably."
Assert-Contains "search trailing-text viewport" $bookSearchBar 'FitTrailingText\(displayText\).*candidate = "…" \+ value\.Substring\(start\)' "single-line search display must retain the trailing typed text and caret when the query exceeds the field width."
Assert-Contains "reusable book search layout" $bookSearchBar "class BookSearchBarLayout.*ScopeLabelPosition.*InputPosition.*InputWidth.*BookSearchBarLayout layout" "book search callers must be able to choose compact geometry without rewriting generated child transforms."
Assert-Contains "scenario search sort non-overlap" $scenarioBookRenderer "SearchBarX = -365f.*SortButtonX = -157f.*ScopeLabelPosition = new Vector3\(-135f, 25f, 0f\).*InputPosition = Vector3\.zero.*InputWidth = 270" "the scenario search input and sort control must remain non-overlapping and inside the left-page bounds."
Assert-Contains "library sort dropdown choices" $scenarioBookRenderer "ScenarioLibrarySortDropdown.*Enum\.GetValues\(typeof\(ScenarioLibrarySortMode\)\).*ScenarioLibrarySortOption_.*SelectSortMode\(option\)" "the library sort control must expose every mode as an explicit dropdown choice."
Assert-Contains "library sort dropdown layer" $scenarioBookRenderer "ScenarioLibrarySortDropdown.*_pagedList\.Viewport\.GetComponent<UIPanel>\(\).*AddComponent<UIPanel>\(\).*pagePanel\.depth \+ 1.*Clipping\.None" "the open sort menu must render in a panel above the clipped browser rows."
Assert-Contains "library sort dropdown opaque backing" $scenarioBookRenderer "ScenarioLibrarySortDropdownOpaqueBacking.*_chrome\.Textures\.Paper\(188, menuHeight\).*Color\.white" "the open sort menu must have an opaque paper backing so browser rows cannot show through gaps or translucent edges."
Assert-NotContains "pin hover tooltip removed" $scenarioBookRenderer "Unpin from top|Pin to top" "pin stars must not open a redundant hover tooltip."
Assert-Contains "flash-free book open ordering" $scenarioBookPanel "StartDataRefresh\(""Loading scenarios\.\.\."", false\);\s*StartCoroutine\(SuppressUnderlyingAfterFirstRender\(\)\).*yield return new WaitForEndOfFrame\(\);.*_underlyingSuppression = _adapter\.SuppressUnderlyingChrome\(\);" "the overlay must build and render once over visible vanilla chrome before suppressing the underlying panel."
Assert-Contains "flash-free book close ordering" $scenarioBookPanel "if \(restoreUnderlyingPanel\).*StartCoroutine\(CloseAfterUnderlyingFirstRender\(root, overlay\)\).*CloseAfterUnderlyingFirstRender.*RestoreUnderlyingPanel\(\);.*yield return new WaitForEndOfFrame\(\);.*overlay\.SetActive\(false\);" "closing the book must restore and render vanilla chrome before hiding the overlay."
Assert-NotContains "render-safe font cache" $uiFontCache "Resources\s*\.\s*FindObjectsOfTypeAll" "font resolution reachable from OnGUI must not enumerate Unity's global object registry."
Assert-Contains "scene-seeded font cache" $uiFontCache "GetComponentsInChildren<UILabel>\(true\).*bitmapFont.*trueTypeFont.*Resources\.GetBuiltinResource<Font>" "font discovery must use an explicit stable scene root with a built-in TTF fallback."

Assert-Contains "runtime save confirmation localization" $scenarioBookPanel 'BeginConfirmation\("Text\.UI\.DeleteSave", true.*MessageBox\.Show\(MessageBoxButtons\.YesNo_Buttons, message,.*localize\)' "the installed browser must retain localized confirmation for destructive save deletion."
Assert-Contains "confirmation completion ownership" $scenarioBookPanel "MessageBoxResponse\(delegate\(int response\).*ResolveConfirmation\(onConfirmed, response\).*private void ResolveConfirmation" "save confirmation callbacks must complete synchronously from MessageBox OnClose instead of depending on a closing coroutine."
Assert-NotContains "confirmation completion ownership" $scenarioBookPanel "StartCoroutine\(ResolveConfirmationAfterClickRelease" "save deletion completion must not be deferred to a coroutine that can stop with the closing panel."
Assert-Contains "editor draft duplication repository" $scenarioDraftRepository 'TryDuplicateDraft\(string draftId, out ScenarioInfo duplicateInfo, out string error\).*CreateDraft\(source\.BaseGameMode\).*Duplicated draft' "the editor assembly must retain repository-backed draft duplication even though the runtime browser no longer exposes it."
Assert-Contains "canonical win-loss conditions" $scenarioDefinitionModel 'WinConditions = new List<ScenarioConditionRef>\(\).*LossConditions = new List<ScenarioConditionRef>\(\)' "win/loss definitions must use the shared typed condition model."
Assert-NotContains "canonical win-loss conditions" $scenarioDefinitionModel '\bConditionDef\b' "the unreleased stringly ConditionDef model must be removed."
Assert-Contains "canonical survive-days condition" $scenarioConditionKindModel 'SurviveDays\s*=\s*12' "relative survival duration must be an explicit typed condition kind."
Assert-Contains "canonical survive-days condition" $scenarioWinLossOutcomeService 'condition\.Kind == ScenarioConditionKind\.SurviveDays.*condition\.Quantity.*_binding\.DayCreated \+ condition\.Quantity - 1' "outcome evaluation must translate typed relative days from the active run binding."
Assert-Contains "quest outcome target picker" $scenarioWorkflowAuthoringContentBuilder "descriptor\.Kind == ScenarioConditionKind\.QuestCompleted.*definition\.Quests\.Quests.*WinLossCommand\.SetTarget\(win, index, quest\.Id\)" "quest outcome conditions must expose authored quest ids as typed selectable targets."
Assert-Contains "quest outcome target mutation" $scenarioWinLossCommandHandler 'WinLossCommandKind\.SetTarget.*condition\.TargetId = command\.TargetId' "quest target selection must persist only the canonical typed target field."
Assert-Contains "canonical user scenario package root" $modApiPaths 'ScenarioPackagesRoot.*Path\.Combine\(UserRoot, "Scenarios"\).*EnsureDirectory\(root\)' "user-installed scenarios must have one canonical root outside arbitrary loaded mods."
Assert-Contains "runtime catalog discovers user scenario packages" ($scenarioCatalog + $scenarioDefinitionComposition) 'ModApiPaths\.ScenarioPackagesRoot.*BuildScenarioRoots\(folders, _userScenarioPackagesRoot\).*roots\[ScenarioCatalogDiskStamp\.NormalizePath\(userScenarioPackagesRoot\)\] = "modapi\.user-scenarios"' "ShelteredAPI must discover the canonical user package root without depending on the optional editor."
Assert-Contains "single editor package lifecycle registration" $scenarioAuthoringModule 'new ScenarioPackageInstaller\(.*IScenarioDefinitionSerializer.*IScenarioDefinitionCatalogService.*new ScenarioPublishExportService\(.*ScenarioPackageInstaller' "the editor composition graph must register one package lifecycle and inject it into publishing."
Assert-Contains "installed package uninstall boundary" $scenarioPackageInstaller 'Uninstall\(string expectedScenarioId, string installPath\).*Path\.GetDirectoryName\(normalizedInstallPath\), _installScenariosRoot.*_serializer\.Load\(installedScenarioPath\).*installedDefinition\.Id, expectedScenarioId.*Directory\.Delete\(normalizedInstallPath, true\).*RefreshDefinitionCatalog' "uninstall must identity-check and delete only a direct canonical-root child before refreshing the catalog."
Assert-Contains "installed package save retention" $scenarioPackageInstaller 'Uninstall\(string expectedScenarioId, string installPath\).*Saved runs and authoring drafts were retained' "the editor-owned package uninstall must retain save archives and drafts and report that fact."
Assert-Contains "produced package uninstall command" ($scenarioPublishCommandHandler + $scenarioPublishAuthoringContentBuilder) 'ScenarioPublishCommand\.UninstallLastExport\(\).*Uninstall local test copy' "the uninstall command must remain reachable only through the post-install presentation action."
Assert-NotContains "retired duplicate package lifecycle" ($scenarioPackageInstaller + $scenarioPublishExport + $scenarioAuthoringModule) 'ScenarioPackageImportService|ScenarioPackageModRootResolver' "the editor must not retain the duplicate import lifecycle or arbitrary loaded-mod root resolver."

# WIZINFO: wizard quick-setting explanations, installed-copy content summary,
# top-issue "next" surfacing on Home, and the optional scenario goal field.
$scenarioEntryFlow = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringEntryFlowService.cs"
$scenarioContentSummary = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioContentSummary.cs"
$scenarioTopIssueResolver = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioTopIssueResolver.cs"
$scenarioMetadataCommand = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\EditorLifecycleCommand.cs"
$scenarioMetadataCommandHandler = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\ScenarioAuthoringCommandHandlers.cs"

Assert-Contains "wizard toggle explanations" $scenarioEntryFlow "Key = SettingSupplies.*?Detail = ""On: shelter starts with only your authored supplies" "supplies quick-setting must state its concrete consequence tied to its toggle."
Assert-Contains "wizard toggle explanations" $scenarioEntryFlow "Key = SettingSuppressRaids.*?Detail = ""On: raiders never breach or attack this shelter\.""" "suppress-raids quick-setting must state raiders never attack."
Assert-Contains "wizard toggle explanations" $scenarioEntryFlow "Key = SettingSuppressVisitors.*?Detail = ""On: wandering NPC visitors never arrive at the shelter\.""" "suppress-visitors quick-setting must state visitors never arrive."

Assert-Contains "installed-copy content summary" $scenarioContentSummary "public int WorldChanges.*public int Cast.*public int StoryStages.*public int TimelineEntries.*public int MapLocations.*public int AssetFiles.*public int RequiredMods" "content summary must derive world/cast/story/timeline/map/assets/mods from the definition."
Assert-Contains "installed-copy content summary" $scenarioContentSummary "ScenarioPackagePlanner\.CollectAssetPaths\(definition\)" "content summary asset-file count must reuse the package asset enumeration."
Assert-Contains "installed-copy semantic descriptions" $scenarioEntryFlow 'editableDefinition != null && !string\.IsNullOrEmpty\(editableDefinition\.Description\).*editableDefinition\.Description.*"No scenario description was provided\."' "copy-an-installed-scenario cards must explain the scenario with its authored description instead of a structural count report."
Assert-Contains "installed-copy card text bounds" $scenarioEntryFlow "float cardHeight = 154f.*rect\.y \+ 40f, rect\.width - 24f, 82f.*rect\.y \+ 128f" "wizard copy cards must reserve separate bounded regions for wrapped descriptions and metadata."

Assert-Contains "home top-issue ranking" $scenarioTopIssueResolver "Severity == ScenarioIssueSeverity\.Error.*return issues\[i\].*Severity == ScenarioIssueSeverity\.Warning.*return issues\[i\]" "top-issue ranking must return blocking errors before advisory warnings."
Assert-Contains "home top-issue reuse" $scenarioTopIssueResolver "ScenarioPlaytestFixActionResolver\.BuildFixAction\(issue\.Message\).*ScenarioPublishAuthoringContentBuilder\.BuildIssueNavigationAction\(issue\)" "top-issue fix action must reuse the playtest fix resolver and the publish issue-row navigation."
Assert-Contains "home top-issue reuse" $scenarioPublishAuthoringContentBuilder "internal static ScenarioAuthoringInspectorAction BuildIssueNavigationAction" "publish issue-row navigation must be shareable as one source of truth."
Assert-Contains "home top-issue surfacing" $scenarioOverviewAuthoringContentBuilder "ScenarioTopIssueResolver\.ResolveTopIssue\(validation\).*Next: " "Home must surface the single highest-priority issue with a Next line."

Assert-Contains "scenario goal field" $scenarioDefinitionModel "public string Goal \{ get; set; \}" "ScenarioDefinition must expose the optional Goal field."
Assert-Contains "scenario goal XML round-trip" $scenarioSerializer "definition\.Goal = ReadText\(meta, ""Goal""\)" "serializer must read the optional <Goal> element."
Assert-Contains "scenario goal XML round-trip" $scenarioSerializer "WriteElement\(writer, ""Goal"", definition\.Goal\)" "serializer must write the optional <Goal> element."
Assert-Contains "scenario goal edit command" ($scenarioMetadataCommand + $scenarioMetadataCommandHandler) "ScenarioMetadataField\.Goal.*ActionDraftGoalPrefix.*EditorLifecycleCommandKind\.UpdateMetadata.*ScenarioMetadataField\.Goal.*definition\.Goal = trimmed" "the typed metadata command handler must commit goal edits."
Assert-Contains "scenario goal home card" $scenarioOverviewAuthoringContentBuilder "EditorLifecycleCommand\.Metadata\(ScenarioMetadataField\.Goal.*FormatVictorySummary" "Home identity card must show the editable typed goal beside its victory condition."
Assert-Contains "scenario goal readme" $scenarioPackagePlan "AppendLine\(""GOAL""\).*definition\.Goal.*Victory condition: " "export README must include the goal and, when present, the victory condition."
Assert-Contains "scenario goal verification" $scenarioVerification "VerifyWizInfoContent.*goalRoundTrip\.Goal == withGoal\.Goal.*ScenarioContentSummary\.Build\(fixture\).*ScenarioTopIssueResolver\.ResolveTopIssue" "framework verification must cover goal round-trip, installed-copy summary, and top-issue ranking."

# TESTCHECKLIST: per-draft author testing evidence, editor-known verification seams,
# non-blocking Test/Export UI, and conditional README honesty output.
Assert-Contains "test checklist fixed model" $scenarioAuthorTestChecklistService 'Started a playtest.*Saved and reloaded during play.*Reached each ending/outcome.*Verified required mods list.*Installed the exported package and played it' "the author checklist must retain all five fixed product-review steps."
Assert-Contains "test checklist internal model" $scenarioAuthorTestChecklistModel 'internal sealed class ScenarioAuthorTestChecklistItem.*bool Checked.*string Note.*DateTime\? CheckedUtc.*ScenarioAuthorTestVerificationSource Source' "checklist entries must be internal and retain checked state, note, timestamp, and verification source."
Assert-NotContains "test checklist excluded from runtime schema" ($scenarioDefinitionModel + $scenarioSerializer) 'AuthorTestChecklist' "runtime scenario definitions and XML must not expose editor-only checklist metadata."
Assert-Contains "test checklist sidecar ownership" $scenarioAuthorTestChecklistSerializer 'SidecarSuffix = "\.editor\.xml".*missingIsEmpty.*ScenarioEditorState.*AuthorTestChecklist' "editor checklist state must use an optional .editor.xml sidecar outside the runtime scenario schema."
Assert-Contains "test checklist sidecar UTC round-trip" $scenarioAuthorTestChecklistSerializer 'DateTime\.TryParse\(.*element\.GetAttribute\("checkedUtc"\).*item\.CheckedUtc = checkedUtc\.ToUniversalTime\(\).*WriteAttributeString\("checkedUtc", item\.CheckedUtc\.Value\.ToUniversalTime\(\)\.ToString\("o", CultureInfo\.InvariantCulture\)\)' "the editor sidecar must parse and write UTC check timestamps."
Assert-Contains "test checklist sidecar source round-trip" $scenarioAuthorTestChecklistSerializer 'element\.GetAttribute\("source"\).*Enum\.Parse\(.*ScenarioAuthorTestVerificationSource.*WriteAttributeString\("source", item\.Source\.ToString\(\)\)' "the editor sidecar must parse and write verification sources."
Assert-Contains "test checklist sidecar note round-trip" $scenarioAuthorTestChecklistSerializer 'SelectSingleNode\("Note"\).*item\.Note = note != null \? note\.InnerText : null.*WriteElementString\("Note", item\.Note\)' "the editor sidecar must parse and write optional notes."
Assert-Contains "test checklist sidecar atomic write" $scenarioAuthorTestChecklistSerializer 'FileShare\.None.*LoadSidecarFile\(tempPath, false.*File\.Replace\(tempPath, sidecarPath.*File\.Move\(tempPath, sidecarPath\)' "checklist sidecars must validate and replace atomically."
Assert-Contains "test checklist playtest auto-check" $scenarioPlaytestOrchestrator 'PlaytestState = ScenarioPlaytestState\.Playtesting;.*MarkPlaytestStarted\(session\)' "a successfully started playtest must mark the editor-verified checklist seam."
Assert-Contains "playtest vanilla controls restore" $scenarioPlaytestOrchestrator 'ReleasePause\("Scenario authoring released simulation\."\);.*_vanillaUiService\.RestoreForPlaytest\(\)' "a successful playtest start must restore vanilla controls after authoring releases its pause."
Assert-Contains "playtest vanilla controls restore" $scenarioPlaytestVanillaUiService '(?=.*panelsToDisable)(?=.*AvatarPanel)(?=.*TimePanel)(?=.*m_bInputActive)(?=.*SetAllowFamilySelection\(true\))(?=.*SelectNextFamilyMember)' "playtest recovery must restore cutscene-hidden HUD panels, panel input, and family selection."
Assert-Contains "dynamic survivor UI readiness" $shelteredCustomScenarioPatches 'HarmonyPatch\(typeof\(UI_CharacterInfo\),\s*"Update"\).*character\.familyMember != null' "dynamic family spawns must defer vanilla character-info updates until UI_Character has bound its FamilyMember."
Assert-Contains "editable field typed transport" ($storyAuthoringCommand + $typedStoryAuthoringCommandHandler) 'IScenarioTextValueCommand.*WithTextValue\(string value\).*return New\(Kind, PrimaryIndex, SecondaryIndex, ChildIndex, Delta, Number, Field, value\).*ScenarioStoryAuthoringService.*TryHandleCommand' "story editable fields must replace the typed command payload before the typed Story handler mutates the draft."
Assert-NotContains "editable field typed transport" ($storyAuthoringCommand + $typedStoryAuthoringCommandHandler + $scenarioStoryAuthoringTypedService) 'Uri\.EscapeDataString|Uri\.UnescapeDataString|StartsWith\(|Substring\(|TryDecodeTokenActionId' "story authoring must not retain a second string action-id parser or URI token transport."

# Typed-only command lane: presentation constructs commands, exactly one registered
# handler owns each command type, and command shape/routing policy has one catalog.
Assert-Contains "typed story command lane" ($scenarioQuestAuthoringContentBuilder + $typedStoryAuthoringCommandHandler) 'StoryAuthoringCommands\..*TypedStoryAuthoringCommandHandler\s*:\s*IScenarioCommandHandler.*command as StoryAuthoringCommand.*TryHandleCommand' "Story presentation and mutation must share the typed Story command lane."
Assert-Contains "single command owner" $scenarioCommandDispatcher '_handlerByCommandType.*FindSoleHandler\(command\).*Multiple scenario command handlers own' "dispatch must cache and enforce exactly one handler owner per concrete command type."
Assert-Contains "authoritative dispatch outcome" $scenarioCommandDispatcher 'internal struct ScenarioCommandDispatchResult.*bool Handled.*bool Changed.*string Message' "dispatch outcomes must use the allocation-free result value with Changed as the mutation authority."
Assert-NotContains "authoritative dispatch outcome" $scenarioCommandDispatcher 'public bool Result|handler\.Handle\(state, command\)\s*\?\?' "dispatch outcomes must not retain the redundant Result alias or impossible null-result fallback."
Assert-Contains "story descriptor source of truth" ($storyAuthoringCommand + $scenarioStoryAuthoringTypedService) 'StoryAuthoringCommandCatalog\.Describe\(Kind\).*descriptor\.Requires.*StoryAuthoringCommandCatalog\.Describe\(command\.Kind\)\.Family.*StoryAuthoringCommandCatalog\.Describe\(command\.Kind\)\.Group' "Story validation and mutation routing must consume the same per-kind descriptor catalog."
Assert-NotContains "story descriptor source of truth" ($storyAuthoringCommand + $scenarioStoryAuthoringTypedService) 'NeedsPrimary|NeedsSecondary|NeedsChild|NeedsDelta|NeedsValue|IsFlowCommand|IsCharacterCommand|IsConversationCommand|Enum\.GetName|kind\s*[<>]=' "Story command classification must not depend on duplicate helpers, enum names, or enum ordinal ranges."

$storyKindBody = [regex]::Match($storyAuthoringCommand, 'internal enum StoryAuthoringCommandKind\s*\{(?<body>.*?)\}', [Text.RegularExpressions.RegexOptions]::Singleline).Groups['body'].Value
$storyKinds = [regex]::Matches($storyKindBody, '\b([A-Za-z][A-Za-z0-9_]*)\b') | ForEach-Object { $_.Groups[1].Value }
$storyCatalogCases = [regex]::Matches($storyAuthoringCommandCatalog, 'case StoryAuthoringCommandKind\.([A-Za-z0-9_]+):') | ForEach-Object { $_.Groups[1].Value }
$storyKindDiff = @(Compare-Object $storyKinds $storyCatalogCases)
$duplicateStoryCatalogCases = @($storyCatalogCases | Group-Object | Where-Object { $_.Count -ne 1 })
if (@($storyKinds).Count -eq 0 -or $storyKindDiff.Count -gt 0 -or $duplicateStoryCatalogCases.Count -gt 0) {
    $failures.Add("story descriptor source of truth: every StoryAuthoringCommandKind must have exactly one descriptor case")
}

foreach ($removedLegacyStorySource in @(
    'ShelteredScenarioEditor\Application\Authoring\ScenarioStoryAuthoringActions.cs',
    'ShelteredScenarioEditor\Application\Authoring\ScenarioMetadataAuthoringActions.cs')) {
    if (Test-Path -LiteralPath (Join-Path $RepoRoot $removedLegacyStorySource)) {
        $failures.Add("typed-only command lane: removed legacy action parser still exists: $removedLegacyStorySource")
    }
}
Assert-Contains "playtest stop reset" $scenarioEditorSession 'ResetStoppedPlaytestWorld\(\).*HasAppliedToCurrentWorld = false;.*AppliedDraftRevision = DraftRevision' "stopping playtest must clear the live-world latch before a restart."
Assert-Contains "playtest stop closes preview lifetime" $scenarioPlaytestOrchestrator 'EndPlaytest\(ScenarioEditorSession session\).*_previewSession\.Close\(\).*session\.PlaytestState = ScenarioPlaytestState\.Paused.*session\.ResetStoppedPlaytestWorld\(\)' "stopping a playtest must dispose the coarse preview session so its binding, seed, and quest carrier cannot survive into the next playtest."
Assert-Contains "playtest fresh start applies draft" $scenarioPlaytestOrchestrator 'PlaytestState == ScenarioPlaytestState\.Playtesting.*Playtest is already running.*session\.ResetStoppedPlaytestWorld\(\).*_previewSession\.StartOrRefresh\(session\.WorkingDefinition, scenarioFilePath\).*session\.MarkAppliedToCurrentWorld\(\)' "every non-active start must apply the current draft through the coarse preview session."
Assert-Contains "preview carrier creation" $scenarioPreviewContracts 'TrySpawnScenario\(playable, out instance, out spawnReason\).*_questInstanceId = instance\.id.*_binding\.ScenarioQuestInstanceId = instance\.id' "the API preview session must create and bind its own completion carrier."
Assert-Contains "preview carrier disposal" $scenarioPreviewContracts 'Dispose\(\).*AbandonQuestCarrier\(\).*_definitions\.ClearPreview\(_runId\).*current\.IsPreview.*_bindings\.SetBinding\(null\)' "disposing a preview must abandon its carrier, clear its process-local definition, and remove only its own preview binding."
Assert-Contains "loaded carrier invalidation" $scenarioRuntimeBindingManager 'HandleAfterLoad.*InvalidateUnavailableCompletionCarrier\(loaded\).*TryGetQuestInstance\(binding\.ScenarioQuestInstanceId\.Value.*binding\.ScenarioQuestInstanceId = null' "a reopened save must invalidate a persisted carrier id that cannot be resolved in the loaded world."
Assert-Contains "preview outcome isolation" ($scenarioWinLossOutcomeService + $scenarioPreviewContracts) '_binding != null && _binding\.IsPreview.*_presentationPending = false.*_outcomeArmed = false.*_pendingPresentation = null.*without end-game presentation' "a preview outcome must remain observable through typed runtime state without arming the installed-game victory/game-over presentation."
Assert-Contains "scenario end-game presenter injection" $scenarioWinLossOutcomeService 'IScenarioEndGamePresenter.*_endGamePresenter\.TryPresent\(presentation' "resolved outcomes must use the injected presentation seam."
Assert-Contains "scenario end-game presentation retry" $scenarioWinLossOutcomeService '_presentationPending.*if \(_presentationPending\).*PresentOutcome\(_pendingPresentation\).*_presentationPending = false' "a resolved outcome must retry presentation until the selected end-game target is ready."
Assert-Contains "scenario outcome per-run reset" $scenarioWinLossOutcomeService 'Initialize\(ScenarioDefinition definition, ScenarioRuntimeBinding binding\).*ResetForNewRun\(\).*ResetForNewRun\(\).*_endGamePresenter\.ResetForNewRun\(\).*_presentationPending = false.*_outcomeArmed = false' "each runtime initialization must clear presenter, pending, and resolved-outcome latches."
Assert-Contains "scenario outcome readback" $scenarioWinLossOutcomeService 'IsOutcomeArmed.*IsPresentationPending' "the harness must have a small readback seam for fresh-run outcome latches."
Assert-Contains "new-run command resets outcome" $scenarioLaunchCoordinator 'MarkSelected\(scenario\.Id\).*_outcomeService\.ResetForNewRun\(\)' "an accepted Direct or setup-backed custom start must tear down the previous outcome before scene handoff."
Assert-Contains "installed end-game presenter boundary" $scenarioEndGamePresenter 'class ScenarioInstalledEndGamePresenter.*IScenarioEndGamePresenter.*TryPresent\(ScenarioEndGamePresentation presentation' "ShelteredAPI must retain one installed-runtime end-game presenter while preview isolation is handled by the coarse preview session."
Assert-Contains "installed outcome latch reset" $scenarioEndGamePresenter 'ResetForNewRun\(\).*ScenarioVictoryPanel\.ResetForNewRun\(\).*Field\("game_over"\).*SetValue\(false\).*ModeResult\.Unresolved' "a new installed run must clear both custom-panel and vanilla game-over latches."
Assert-Contains "survival scenario victory branch" $scenarioEndGamePresenter 'UsesScenarioVictoryPanel.*ScenarioVictoryPanel\.TryShow.*baseGameMode != ScenarioBaseGameMode\.Surrounded.*baseGameMode != ScenarioBaseGameMode\.Stasis' "Survival authored wins must use the ShelteredAPI victory panel while native success modes retain vanilla flow."
Assert-Contains "scenario victory panel chrome" $scenarioVictoryPanel 'BasePanel.*ScenarioDisplayName.*FieldManualWindowChrome\.BuildBook.*"Scenario Complete".*FulfilledConditionText.*ScenarioVictoryContinue' "the authored victory panel must use Field Manual chrome and show scenario, day, condition, and Continue content."
Assert-Contains "scenario victory panel continue" $scenarioVictoryPanel 'TooltipperObj\.ShowTooltip\(null\).*DeleteCurrentSlot\(\).*ShowLoadingScreen\("MenuScene"\)' "scenario victory Continue must mirror the vanilla game-over menu transition."
Assert-Contains "scenario victory panel teardown" $scenarioVictoryPanel 'ResetForNewRun\(\).*IsPanelOnStack\(panel\).*PopPanel\(panel\).*ResetForNewRun\(\).*DeleteCurrentSlot' "victory Continue and new-run initialization must remove the retained panel from the vanilla stack."
Assert-Contains "fresh installed runtime journal scope" $scenarioRuntimeStateService 'binding\.IsPreview \? "preview:" : "run:".*binding\.RunId' "installed runs and process-local previews must receive distinct per-run journal scopes."
Assert-Contains "runtime binding run id persistence" $scenarioRuntimeBindingPersistence 'SaveLoad\("RunId", ref runId\).*binding\.RunId = runId.*runId = binding\.RunId' "per-run journal scope must survive save and load."
Assert-Contains "installed vanilla game-over latch" $scenarioEndGamePresenter 'UpdateModeResult\(result\).*Field\("game_over"\).*Method\("OnGameOver"\).*gameOverField\.SetValue\(true\).*onGameOver\.GetValue\(\).*UpdateModeResult\(result\)' "installed outcomes must run the complete vanilla game-over latch flow while preserving authored WIN/LOSS."
Assert-Contains "scenario outcome executable contracts" $scenarioRuntimeOutcomeVerification 'VerifyInstalledPresenterModeBranching.*VerifyRetryableEffectContract.*ShouldJournalEffectFailure' "framework verification must cover installed presenter mode branching and retryable-not-consumed semantics."
Assert-NotContains "playtest fresh start stale refusal" $scenarioPlaytestOrchestrator 'Playtest not restarted: the running world predates recent draft edits|staleLiveWorld|reusedLiveWorld' "a paused/fresh playtest start must not be refused for a stale-world latch."
Assert-Contains "test checklist reinstall auto-check" $scenarioPublishExport 'result != null && result\.Success.*MarkExportReinstalled' "a successful publish.export.install action must mark the editor-verified reinstall seam."
Assert-Contains "test checklist Test UI" $scenarioAuthorTestChecklistSection 'VERIFIED BY THE EDITOR.*SELF-ATTESTED.*Editable = true.*Title = "Did you test it\?"' "the Test-stage card must show editable notes and visually distinguish editor verification from self-attestation."
Assert-Contains "test checklist Export UI" $scenarioAuthorTestChecklistSection 'of 5 test steps done.*Export is still allowed; completing the author test checklist is encouraged' "the export summary must report progress and encourage completion without blocking."
Assert-Contains "test checklist README honesty" $scenarioPackagePlan 'BuildReadmeHonestyLine\(editorSession\).*if \(!string\.IsNullOrEmpty\(honestyLine\)\).*AppendLine\(honestyLine\)' "PACKAGEUX README output must add the honesty line only when the editor session checklist supplies one."
Assert-Contains "test checklist executable contracts" $scenarioAuthorTestChecklistVerification 'MarkPlaytestStarted.*MarkExportReinstalled.*Runtime scenario XML contains editor checklist metadata.*Checklist sidecar round-trip lost checked state.*Published package included editor-only checklist state.*README included an honesty line for a note-only checklist' "framework verification must cover schema separation, sidecar round-trip/auto-check behavior, package exclusion, and conditional README output."

# ACTIONCOVER: every direct IMGUI event surface is either mapped to a registered
# semantic action family or carries a documented OS-input exemption.
$coveragePath = Join-Path $RepoRoot "tools\ScenarioAuthoringRendererActionCoverage.json"
$coverage = Get-Content -LiteralPath $coveragePath -Raw | ConvertFrom-Json
$coverageByKey = @{}
foreach ($entry in $coverage.interactiveMethods) {
    if ([string]::IsNullOrWhiteSpace([string]$entry.key) -or [string]::IsNullOrWhiteSpace([string]$entry.actionFamily)) {
        $failures.Add("renderer action coverage manifest: interactive entries require key and actionFamily")
        continue
    }
    if ($coverageByKey.ContainsKey([string]$entry.key)) {
        $failures.Add("renderer action coverage manifest: duplicate key $($entry.key)")
    }
    $coverageByKey[[string]$entry.key] = $entry
}
$exemptionsByKey = @{}
foreach ($entry in $coverage.exemptions) {
    if ([string]::IsNullOrWhiteSpace([string]$entry.key) -or [string]::IsNullOrWhiteSpace([string]$entry.reason) -or [string]::IsNullOrWhiteSpace([string]$entry.osClickFallback)) {
        $failures.Add("renderer action coverage manifest: exemptions require file/method key, reason, and OS-click fallback")
        continue
    }
    if ($coverageByKey.ContainsKey([string]$entry.key) -or $exemptionsByKey.ContainsKey([string]$entry.key)) {
        $failures.Add("renderer action coverage manifest: duplicate action/exemption key $($entry.key)")
    }
    $exemptionsByKey[[string]$entry.key] = $entry
}

$rendererRoot = Join-Path $RepoRoot "ShelteredScenarioEditor\Presentation\Authoring\Shell\Rendering"
$interactionPattern = '(?:GUI|GUILayout)\.(?:Button|Toggle|HorizontalSlider|VerticalSlider|SelectionGrid|TextField|TextArea)|DrawPlainButton\(|EventType\.MouseDown'
$methodPattern = '^\s*private\s+(?:static\s+)?[\w<>\[\],]+\s+(\w+)\s*\('
$discovered = @{}
foreach ($file in Get-ChildItem -LiteralPath $rendererRoot -Filter 'ScenarioAuthoringShell*ImguiRenderer.cs') {
    $method = $null
    foreach ($line in Get-Content -LiteralPath $file.FullName) {
        if ($line -match $methodPattern) { $method = $matches[1] }
        if ($line -match $interactionPattern) {
            if ([string]::IsNullOrEmpty($method)) {
                $failures.Add("renderer action coverage scan: could not resolve method for $($file.Name)")
                continue
            }
            $key = "$($file.Name)::$method"
            $discovered[$key] = $true
            if (-not $coverageByKey.ContainsKey($key) -and -not $exemptionsByKey.ContainsKey($key)) {
                $failures.Add("renderer action coverage scan: uncovered interactive method $key")
            }
        }
    }
}
foreach ($key in $coverageByKey.Keys) {
    if (-not $discovered.ContainsKey($key)) {
        $failures.Add("renderer action coverage manifest: stale interactive method $key")
    }
}
foreach ($key in $exemptionsByKey.Keys) {
    if ($key -like 'ScenarioAuthoringShell*ImguiRenderer.cs::*' -and -not $discovered.ContainsKey($key)) {
        $failures.Add("renderer action coverage manifest: stale renderer exemption $key")
    }
}

$rendererManifestSource = Read-RepoFile "ShelteredScenarioEditor\Presentation\Authoring\Shell\ScenarioAuthoringRendererActionManifest.cs"
$rendererContractsSource = Read-RepoFile "ShelteredScenarioEditor\Application\Authoring\ScenarioAuthoringContracts.cs"
$rendererInteractionCommandsSource = Read-RepoFile "ShelteredScenarioEditor\Application\Commands\RendererInteractionCommand.cs"
$rendererCoverageSource = $rendererManifestSource + $rendererContractsSource + $rendererInteractionCommandsSource
foreach ($entry in $coverage.interactiveMethods) {
    $family = [string]$entry.actionFamily
    if (($family.StartsWith('shell.') -or $family.StartsWith('sprite_')) -and $rendererCoverageSource.IndexOf($family, [StringComparison]::Ordinal) -lt 0) {
        $failures.Add("renderer action coverage manifest: action family '$family' is not registered by the product manifest/contracts")
    }
}

$actionCoverageVerification = Read-RepoFile "ShelteredScenarioEditor\Diagnostics\ScenarioAuthoringActionCoverageVerification.cs"
Assert-Contains "renderer action runtime fixture" $actionCoverageVerification 'ScenarioAuthoringRendererActionManifest\.Build\(.*BuildContractWindow\(shell\).*RequireFamily\(ids, RendererInteractionAutomationIds\.ActionRendererMapFilterTogglePrefix.*Require\(ids, ScenarioAuthoringActionIds\.ActionRendererPlacementDone.*visuals\.snap_to_grid.*visuals\.show_grid' "runtime verification must build the serialized semantic-action window and assert the known action families."
Assert-Contains "asset browser recent runtime fixture" $actionCoverageVerification 'RecordRecent\(recentState.*RecentLimit.*fixture\.asset\.10.*IsRecent\(recentState, "fixture\.asset\.0"\)' "Runtime verification must cover recent ordering, deduplication, and bounded eviction."
Assert-Contains "recursive shell action projection" $rendererManifestSource 'CollectWindows\(actions.*CollectDocument\(actions.*CollectHelp\(actions.*CollectTutorial\(actions.*CollectTour\(actions.*CollectSettings\(actions' "the shell contract projection must recursively include windows, focused documents, popups/help/tutorial/tour, and settings."
Assert-Contains "semantic contract serializer window" $rendererManifestSource 'Id = "contract\.semantic_actions".*Visible = false.*Items = items' "the existing shell serializer must receive a non-rendered window containing the exhaustive action/field projection."

# Compile the real neutral dispatcher with isolated logging/ownership fixtures.
$dispatchSource = Read-RepoFile "ModAPI\Core\SubscriberDispatch.cs"
$sharedGame = Read-RepoFile "ShelteredAPI\Events\GameEvents.cs"
$sharedRuntime = Read-RepoFile "ShelteredAPI\Characters\Internal\CharacterRuntime.cs"
$characterQuery = Read-RepoFile "ShelteredAPI\Characters\Models\CharacterQuery.cs"
$shelteredActors = Read-RepoFile "ShelteredAPI\Actors\ActorSystem.cs"
$characterSystemImpl = Read-RepoFile "ShelteredAPI\Characters\Internal\CharacterEffectSystemImpl.cs"
Assert-Contains "character query custom data" $characterQuery 'WithData<T>\(string key\).*HasCustomData\(key\).*GetCustomData<object>\(key\) is T' "WithData<T> must test the custom-data key and the requested value type."
Assert-NotContains "character query custom data" $characterQuery 'WithData<T>\(string key\)\s*\{\s*_predicates\.Add\(delegate\(ICharacterProxy c\) \{ return c != null && string\.Equals\(c\.Data\.PersistenceKey' "WithData<T> must not compare the persistence key."
Assert-Contains "actor lookup identity" $shelteredActors 'TryGetCharacter\(ActorId actorId.*GetCharacterByActorId\(actorId\)' "TryGetCharacter must resolve by the full actor identity."
Assert-NotContains "actor lookup identity" $shelteredActors 'GetByUniqueId\(actorId\.LocalId\)' "TryGetCharacter must not drop the actor kind and domain."
Assert-Contains "actor lookup identity" $characterSystemImpl 'GetCharacterByActorId\(ActorId actorId\).*ActorKind\.Player:.*_liveFamily.*ActorKind\.Visitor:.*_liveVisitors.*ActorKind\.Synthetic:.*NormalizeDomain\(actorId\.Domain\), NormalizeDomain\(synthetic\.SourceMod\)' "actor lookup must pick the store by kind and match the synthetic source-mod domain."
Assert-Contains "live character edits" $sharedRuntime 'internal void Bind\(FamilyMember member\).*PullFromGame\(game, sameObject\).*internal void Bind\(NpcVisitor npc\).*PullFromGame\(game, sameObject\)' "refreshing a live character must keep pending mod edits to the same game object."
Assert-NotContains "live character edits" $sharedRuntime 'FillFromFamilyMember\(_data, member\)|FillFromVisitor\(_data, npc\)' "refreshing a live character must not copy game values over the mod-facing data."
Assert-Contains "live character edits" $sharedRuntime 'keepPendingEdits && !EqualityComparer<T>\.Default\.Equals\(current, synced\) \? current : game' "only fields edited since the last sync may survive a refresh."
Assert-Contains "live stat writeback" $sharedRuntime 'WriteStatLevel\(stats\.Strength.*WriteStatLevel\(stats\.Dexterity.*WriteStatLevel\(stats\.Intelligence.*WriteStatLevel\(stats\.Charisma.*WriteStatLevel\(stats\.Perception' "every editable stat level must be written back to the game."
Assert-Contains "live stat writeback" $sharedRuntime 'desired - stat\.LevelModifier.*SetInitialLevel\(baseLevel, stat\.LevelCap\)' "stat writeback must keep the level modifier and the cap."
$argsStart = $sharedGame.IndexOf('    public sealed class CharacterDeathEventArgs')
$argsEnd = $sharedGame.IndexOf('    /// <summary>', $sharedGame.IndexOf('    public sealed class ObjectDegradingEventArgs'))
# Use the next central-owner summary, rather than the property's XML summary.
$argsEnd = [regex]::Match($sharedGame, '    /// <summary>\s*/// Central event bus').Index
$eventsStart = $sharedGame.IndexOf('        internal static event Action<ExplorationManager>')
$eventsEnd = $sharedGame.IndexOf('        public static event Action<int> OnNewDay;')
$attributesStart = $sharedRuntime.IndexOf('    internal sealed class BasicCharacterAttributes')
$attributesEnd = $sharedRuntime.IndexOf('    internal sealed class EffectContext')
$sharedUi = Read-RepoFile "ShelteredAPI\Events\UIEvents.cs"
$uiStart = $sharedUi.IndexOf('        internal static event Action<TradingPanel>')
$uiEnd = $sharedUi.IndexOf('        // Panel lifecycle events')
$sharedSources = @(
    (Read-RepoFile "tools\SharedModHooks.ContractFixture.cs"),
    (Read-RepoFile "ShelteredAPI\Characters\Models\AttributeModifier.cs"),
    (Read-RepoFile "ShelteredAPI\Characters\Models\CharacterSaveData.cs"),
    (Read-RepoFile "ShelteredAPI\Characters\Abstractions\ICharacterAttributes.cs"),
    ('namespace ShelteredAPI.Characters.Internal {' + $sharedRuntime.Substring($attributesStart, $attributesEnd - $attributesStart) + '}'),
    ('namespace ShelteredAPI.Characters.Models { public partial class CharacterQuery {' + (Read-ContractMethod $characterQuery 'public CharacterQuery WithAttribute(') + '}}'),
    ('namespace ShelteredAPI.Events {' + $sharedGame.Substring($argsStart, $argsEnd - $argsStart) + 'internal static class GameEvents {' + $sharedGame.Substring($eventsStart, $eventsEnd - $eventsStart) + '}}'),
    ('namespace ShelteredAPI.Events { internal static class UIEvents {' + $sharedUi.Substring($uiStart, $uiEnd - $uiStart) + '}}'),
    (Read-RepoFile "ShelteredAPI\Events\SharedPanelPatches.cs"),
    (Read-RepoFile "ShelteredAPI\Events\SharedGamePatches.cs"),
    (Read-RepoFile "ShelteredAPI\Characters\PartyPatches.cs"),
    (Read-RepoFile "ShelteredAPI\Map\MapGenerationPolicies.cs"),
    (Read-RepoFile "ShelteredAPI\Map\Internal\MapGenerationPolicyRegistry.cs"),
    (Read-RepoFile "ShelteredAPI\Map\Internal\MapSizeGenerationScope.cs")
)
$appearanceOwner = Read-RepoFile "ShelteredAPI\Scenarios\Infrastructure\Assets\ScenarioCharacterAppearanceService.cs"
$characterFacade = Read-RepoFile "ShelteredAPI\Characters\ShelteredCharacters.cs"
Assert-Contains "body facade shares appearance owner" $characterFacade 'TryGetBody.*ScenarioCharacterAppearanceService.TryGetBody.*TrySetBody.*ScenarioCharacterAppearanceService.TrySetBody' "body access must reuse the scenario appearance owner."
Assert-Contains "body swap persistence" $appearanceOwner 'OriginalHeadTextureField.SetValue.*OriginalTorsoTextureField.SetValue.*OriginalLegTextureField.SetValue.*UpdateAvatarSprite' "swapping a body must align original texture identities and refresh the avatar."
Assert-Contains "body swap preservation" $appearanceOwner 'localScale = scale.*localPosition = position.*HairColor, hair.*SkinColor, skin.*ShirtColor, shirt.*PantsColor, pants' "swapping a body must preserve transform and colors."
$sharedHosts = (Read-RepoFile "ShelteredAPI\Events\SharedGamePatches.cs") + (Read-RepoFile "ShelteredAPI\Events\SharedPanelPatches.cs") + (Read-RepoFile "ShelteredAPI\Characters\Internal\CharacterAttributePatches.cs")
Assert-NotContains "shared hooks coexist" $sharedHosts 'bool Prefix\(|return false;' "new bridge prefixes must never suppress vanilla or another mod's patch."
Assert-Contains "speed uses existing bound attributes" (Read-RepoFile "ShelteredAPI\Characters\Internal\CharacterAttributePatches.cs") 'FindBoundAttributes\(__instance\).*ApplyTo\("WalkSpeed", __result\)' "speed must use the existing attribute owner without constructing proxies."
$eventFacade = Read-RepoFile "ShelteredAPI\Events\ShelteredEvents.cs"
foreach ($event in @('CharacterDied','CharacterFatalDamageStarting','CharacterFatalDamage','ObjectDegrading','ExpeditionTick','TradeUpdated','TradeSelectionLabelsUpdated','ExpeditionPanelShown','ExpeditionPanelUpdated')) {
    Assert-Contains "shared event $event" $eventFacade ("event Action<[^>]+> " + $event + '\s*\{\s*add \{ (GameEvents|UIEvents)\.On' + $event + ' \+= value; \}\s*remove \{ (GameEvents|UIEvents)\.On' + $event + ' -= value;') "the public facade must forward add and remove to an existing owner."
}
$dispatchFixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;
using ModAPI.Util;
using UnityEngine;
using ShelteredAPI.Characters.Abstractions;
using ShelteredAPI.Characters.Models;
namespace ShelteredAPI.Characters.Abstractions { public enum CharacterSource { Family } }
namespace ModAPI.Core {
    public sealed class ModEntry { public string Id = "fixture.owner"; }
    public static class ModRegistry {
        public static bool TryGetModByAssembly(Assembly assembly, out ModEntry entry) {
            entry = new ModEntry(); return true;
        }
    }
    public static class MMLog {
        public static readonly Dictionary<string, string> Warnings = new Dictionary<string, string>();
        public static void WarnOnce(string key, string message) {
            if (!Warnings.ContainsKey(key)) Warnings.Add(key, message);
        }
    }
    public static class DispatchContractFixture {
        private static void Throw(int value) { throw new InvalidOperationException("fixture failure"); }
        public static void Verify() {
            int result = 0;
            Action<int> subscribers = Throw;
            subscribers += delegate(int value) { result += value; };
            SubscriberDispatch.Invoke(subscribers, "fixture", 3);
            SubscriberDispatch.Invoke(subscribers, "fixture", 3);
            if (result != 6) throw new Exception("Throwing subscriber skipped a later subscriber");
            if (MMLog.Warnings.Count != 1) throw new Exception("Expected one warning per failing handler");
            foreach (string message in MMLog.Warnings.Values)
                if (!message.Contains("fixture.owner") || !message.Contains("fixture failure"))
                    throw new Exception("Warning lost subscriber ownership or original exception");
            SubscriberDispatch.Invoke(null, "empty");
        }
    }
}
"@
try {
    $productionSources = @($dispatchSource) + $sharedSources | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    Add-Type -TypeDefinition ($dispatchFixture + [Environment]::NewLine + ($productionSources -join [Environment]::NewLine))
    [ModAPI.Core.DispatchContractFixture]::Verify()
    $script:contractCount += 4
    [SharedModHooksContractFixture]::Verify()
    $script:contractCount += [SharedModHooksContractFixture]::Count
} catch {
    $failures.Add("shared hooks runtime contract: " + $_.Exception.Message)
}

try {
    $appearanceSources = @(
        (Read-RepoFile 'ShelteredAPI\Characters\Abstractions\ICharacterData.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Models\CharacterDataModel.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Models\CharacterSaveData.cs'),
        ('namespace ShelteredAPI.Characters.Internal {' + (Read-ContractMethod $sharedRuntime 'internal static class RuntimeSerialization') + '}'),
        ('namespace ShelteredAPI.Characters.Internal {' + (Read-ContractMethod $sharedRuntime 'internal static class CharacterFactory') + '}')
    ) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    $appearanceMethods = @('private void PullFromGame(', 'private static T Pick<T>(', 'private void SyncAppearance(', 'private static bool TrySetField(') | ForEach-Object { Read-ContractMethod $sharedRuntime $_ }
    $appearanceMethods += Read-ContractMethod $characterSystemImpl 'private static CharacterSaveData ToSaveData('
    $appearanceCompilation = (Read-RepoFile 'tools\CharacterAppearance.ContractFixture.cs') + ($appearanceSources -join [Environment]::NewLine) + 'public partial class CharacterAppearanceContractFixture {' + ($appearanceMethods -join [Environment]::NewLine) + '}'
    $appearanceCompilation = $appearanceCompilation.Replace('ShelteredAPI.', 'AppearanceFixture.')
    Add-Type -TypeDefinition ('namespace AppearanceContract {' + $appearanceCompilation + '}')
    [AppearanceContract.CharacterAppearanceContractFixture]::Verify()
    $script:contractCount += [AppearanceContract.CharacterAppearanceContractFixture]::Count
    Assert-Contains 'synthetic color restoration' $characterSystemImpl 'p.Data.SkinColor = new Color\(data.SkinColor\[0\], data.SkinColor\[1\], data.SkinColor\[2\], data.SkinColor\[3\]\).*p.Data.HairColor = new Color\(data.HairColor\[0\], data.HairColor\[1\], data.HairColor\[2\], data.HairColor\[3\]\)' 'Synthetic restore must apply every saved color channel.'
} catch {
    $failures.Add('character appearance runtime contract: ' + $_.Exception.Message)
}

# Execute the production effect owner with isolated callback stand-ins.
try {
    $effectsStart = $sharedRuntime.IndexOf('    internal sealed class BasicCharacterEffects')
    $effectsEnd = $sharedRuntime.IndexOf('        internal List<EffectSaveData>', $effectsStart)
    $contextStart = $sharedRuntime.IndexOf('    internal sealed class EffectContext')
    $contextEnd = $sharedRuntime.IndexOf('    internal static class CharacterFactory', $contextStart)
    $effectSources = @(
        (Read-RepoFile 'ShelteredAPI\Characters\Abstractions\ICharacterEffect.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Abstractions\ICharacterEffects.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Models\EffectInstance.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Abstractions\ICharacterData.cs'),
        (Read-RepoFile 'ShelteredAPI\Characters\Models\CharacterDataModel.cs'),
        ('namespace ShelteredAPI.Characters.Internal {' + $sharedRuntime.Substring($effectsStart, $effectsEnd - $effectsStart) + '}' + $sharedRuntime.Substring($contextStart, $contextEnd - $contextStart) + '}')
    ) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    $fixture = (Read-RepoFile 'tools\CharacterEffects.ContractFixture.cs').Replace('using System.Linq;', 'using System.Linq; using ModAPI.Util;')
    $effectCompilation = ($fixture + [Environment]::NewLine + ($effectSources -join [Environment]::NewLine)).Replace('ShelteredAPI.', 'EffectFixture.').Replace('ModAPI.Util', 'EffectFixture.Util')
    Add-Type -TypeDefinition $effectCompilation
    [CharacterEffectsContractFixture]::Verify()
    $script:contractCount += [CharacterEffectsContractFixture]::Count
    Assert-Contains 'live custom data notifications' $sharedRuntime 'CreateFromFamilyMember\(member\);\s*_data.CustomDataChanged = NotifyCustomDataChanged;.*CreateFromVisitor\(npc\);\s*_data.CustomDataChanged = NotifyCustomDataChanged;' 'Both live proxy kinds must forward custom-data writes.'
    Assert-Contains 'synthetic custom data notifications' $characterSystemImpl 'data.CustomDataChanged = delegate\(string changedKey, object value\) \{ OnDataChangedInternal\(p, changedKey, value\); \}' 'Synthetic custom-data writes must reach the same event owner.'
    Assert-NotContains 'custom data event meaning' $sharedRuntime '_dataChanged\(this, "state", State\)' 'Frame ticks must not emit a custom-data change without a write.'
} catch {
    $failures.Add('character effects runtime contract: ' + $_.Exception.Message)
}

try {
    $persistenceSources = @(
        (Read-RepoFile 'tools\Persistence.ContractFixture.cs'),
        (Read-RepoFile 'ShelteredAPI\Persistence\ModPersistence.cs'),
        (Read-RepoFile 'ShelteredAPI\Persistence\ModList.cs'),
        (Read-RepoFile 'ShelteredAPI\Persistence\ModDictionary.cs')
    ) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    # Windows PowerShell's compiler needs equivalent syntax for these newer C# forms.
    $persistenceCompilation = ($persistenceSources -join [Environment]::NewLine).Replace('public bool IsReadyForLoad() => true;', 'public bool IsReadyForLoad() { return true; }').Replace('public bool IsRelocationEnabled() => true;', 'public bool IsRelocationEnabled() { return true; }').Replace('T val = default;', 'T val = default(T);').Replace('TValue val = default;', 'TValue val = default(TValue);')
    Add-Type -TypeDefinition ('namespace PersistenceFixture { using System; using System.Collections.Generic; using ModAPI.Harmony;' + $persistenceCompilation + '}')
    [PersistenceFixture.PersistenceContractFixture]::Verify()
    $script:contractCount += [PersistenceFixture.PersistenceContractFixture]::Count
} catch {
    $failures.Add('persistent collections runtime contract: ' + $_.Exception.Message)
}

try {
    $actorOwner = Read-RepoFile 'ShelteredAPI\Actors\Internal\ActorSystemImpl.cs'
    $actorMethods = @(
        'private static ActorProfileComponent BuildProfile(FamilyMember', 'private static ActorProfileComponent BuildProfile(NpcVisitor',
        'private bool BindLocked(', 'private bool RemoveBindingLocked(', 'private bool HasBindingTypeLocked(',
        'private static string NormalizeKey(', 'private static string BuildBindingIndexKey(',
        'private static bool IsValidBindingType(', 'private static bool IsOwnedBindingType(',
        'private static void AddToStringIndex(', 'private static void RemoveFromStringIndex(',
        'private bool MatchesQueryLocked(', 'private static ActorEventEnvelope CloneEvent(',
        'private static bool IsOwnedComponentId(', 'private static bool IsValidComponentId(',
        'private ActorComponentWriteResult SetComponentLocked(', 'private bool AreComponentsEquivalentLocked(',
        'private sealed class ActorComponentSlot',
        'private void RestoreComponentLocked(', 'private void HydrateUnknownSlotsLocked(',
        'private ActorComponentSaveEntry BuildComponentSaveEntryLocked(',
        'private void RaiseActorCreated(', 'private void RaiseActorDestroyed(', 'private void RaiseActorStateChanged(', 'private void Publish(',
        'private sealed class ActorSubscription :'
    ) | ForEach-Object { Read-ContractMethod $actorOwner $_ }
    $actorModels = [regex]::Replace((Read-RepoFile 'ModAPI\Actors\Models\ActorModels.cs'), '(?m)^using [^\r\n]+\r?\n', '')
    $actorModels += [regex]::Replace((Read-RepoFile 'ModAPI\Actors\Models\ActorComponents.cs'), '(?m)^using [^\r\n]+\r?\n', '')
    $actorModels += [regex]::Replace($dispatchSource, '(?m)^using [^\r\n]+\r?\n', '')
    $actorFixture = Read-RepoFile 'tools\ActorIdentity.ContractFixture.cs'
    Add-Type -TypeDefinition ('namespace ActorIdentityFixture { using System; using System.Collections.Generic; using System.Reflection; using ModAPI.Actors; using ModAPI.Core;' + $actorModels + $actorFixture + 'public sealed partial class ActorIdentityContractFixture {' + ($actorMethods -join [Environment]::NewLine) + '}}')
    [ActorIdentityFixture.ActorIdentityContractFixture]::Verify()
    $script:contractCount += [ActorIdentityFixture.ActorIdentityContractFixture]::Count
    Assert-Contains 'queue subscriber isolation' (Read-RepoFile 'ShelteredAPI\Queues\Internal\PlayerQueueRuntime.cs') 'SubscriberDispatch.Invoke\(QueueChanged,' 'Queue callbacks must survive another subscriber throwing.'
    Assert-Contains 'six hour subscriber isolation' (Read-RepoFile 'ShelteredAPI\Events\GameTimeTriggerHelper.cs') 'SubscriberDispatch.Invoke\(OnSixHourTick,' 'Six-hour callbacks must survive another subscriber throwing.'
    Assert-Contains 'staggered subscriber isolation' (Read-RepoFile 'ShelteredAPI\Events\GameTimeTriggerHelper.cs') 'SubscriberDispatch.Invoke\(OnStaggeredTick,' 'Staggered callbacks must survive another subscriber throwing.'
} catch {
    $failures.Add('actor identity runtime contract: ' + $_.Exception.Message)
}

try {
    $queueModels = [regex]::Replace((Read-RepoFile 'ModAPI\Actors\Models\ActorModels.cs') + (Read-RepoFile 'ShelteredAPI\Queues\PlayerQueueContracts.cs'), '(?m)^using [^\r\n]+\r?\n', '')
    $queueRestore = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Queues\Internal\PlayerQueueRuntime.cs') 'internal static PlayerQueueRestoreResult Restore('
    Add-Type -TypeDefinition ('namespace QueueFixture { using System; using System.Collections.Generic; using System.Reflection; using System.Collections.ObjectModel; using ModAPI.Actors; using ShelteredAPI.Queues;' + $queueModels + (Read-RepoFile 'tools\PlayerQueue.ContractFixture.cs') + 'public static partial class PlayerQueueContractFixture {' + $queueRestore + '}}')
    [QueueFixture.PlayerQueueContractFixture]::Verify()
    $script:contractCount += [QueueFixture.PlayerQueueContractFixture]::Count
    Assert-Contains 'queue snapshot instance capture' (Read-RepoFile 'ShelteredAPI\Queues\Internal\PlayerQueueRuntime.cs') 'restorePayload,\s*member\);' 'Restore snapshots must capture their live owner instance.'
} catch {
    $failures.Add('player queue session runtime contract: ' + $_.Exception.Message)
}

try {
    $inventoryRemove = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Content\Compatibility\InventoryHelper.cs') 'public static bool TryRemoveFromInventory('
    $inventoryRemove = $inventoryRemove.Replace('if (ResolveItemType(itemId, out var type))', 'ItemManager.ItemType type; if (ResolveItemType(itemId, out type))')
    $inventoryCount = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Adapters\GameHelperExtensions.cs') 'internal static int GetItemCountStrict('
    Add-Type -TypeDefinition ('namespace InventoryFixture { using System;' + (Read-RepoFile 'tools\Inventory.ContractFixture.cs') + 'public static partial class InventoryContractFixture {' + $inventoryRemove + $inventoryCount + '}}')
    [InventoryFixture.InventoryContractFixture]::VerifyRemoval()
    [InventoryFixture.InventoryContractFixture]::VerifyCounts()
    $script:contractCount += [InventoryFixture.InventoryContractFixture]::Count
} catch {
    $failures.Add('inventory removal runtime contract: ' + $_.Exception.Message)
}

try {
    $assignmentSource = Read-RepoFile 'ShelteredAPI\Storage\CharacterItemAssignments.cs'
    $assignmentEnd = $assignmentSource.IndexOf('    internal sealed class CharacterItemAssignmentPersistence')
    $storeSources = @(
        (Read-RepoFile 'tools\Storage.ContractFixture.cs'),
        ('namespace ShelteredAPI.Storage { internal partial class InventoryItemStore {' + (Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Storage\InventoryItemStore.cs') 'public override ItemTransferResult Add(') + '}}'),
        ('namespace ShelteredAPI.Storage { internal static partial class ShelteredStores {' + (Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Storage\ShelteredStores.cs') 'public static ItemTransferResult Transfer(') + (Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Storage\ShelteredStores.cs') 'private static void RollbackTransfer(') + '}}'),
        (Read-RepoFile 'ModAPI\Actors\Models\ActorModels.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\CharacterItemAssignmentContracts.cs'),
        ($assignmentSource.Substring(0, $assignmentEnd) + '}'),
        (Read-RepoFile 'ShelteredAPI\Storage\ItemStoreContracts.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\ItemStoreBase.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\ModItemStoreState.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\ModItemReservation.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\ModItemStore.cs'),
        (Read-RepoFile 'ShelteredAPI\Storage\ModItemStoreRegistry.cs')
    ) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    Add-Type -TypeDefinition ('namespace StoreFixture { using System; using System.Collections.Generic; using ShelteredAPI.Content; using ModAPI.Actors; using ShelteredAPI.Actors;' + ($storeSources -join [Environment]::NewLine) + '}')
    [StoreFixture.StorageContractFixture]::Verify()
    $script:contractCount += [StoreFixture.StorageContractFixture]::Count
    $storePersistence = Read-RepoFile 'ShelteredAPI\Storage\ModItemStorePersistence.cs'
    Assert-Contains 'mod store session reset' $storePersistence 'ModPersistence.Register\(Instance, ModItemStoreRegistry.ResetContents\)' 'Registered stores must clear their contents when a new session starts.'
    Assert-Contains 'mod store missing group' $storePersistence 'if \(data.isLoading\) ModItemStoreRegistry.ResetContents\(\);\s*data.GroupStart' 'A missing store group must not retain the previous save contents.'
    Assert-Contains 'character assignment session reset' $assignmentSource 'ModPersistence.Register\(Instance, CharacterItemAssignmentService.Instance.ResetForSession\)' 'Assignments must clear on a new session.'
    Assert-Contains 'character assignment missing group' $assignmentSource 'if \(data.isLoading\) CharacterItemAssignmentService.Instance.ResetForSession\(\);\s*data.GroupStart' 'A missing assignment group must not retain metadata from another save.'
} catch {
    $failures.Add('mod stores runtime contract: ' + $_.Exception.Message)
}

try {
    $lifetimeMethods = (Read-ContractMethod $characterSystemImpl 'public void UnregisterCharacter(') + (Read-ContractMethod $characterSystemImpl 'private void HandleSessionStarted(')
    $lifetimeFixture = Read-RepoFile 'tools\CharacterLifetime.ContractFixture.cs'
    $lifetimeModels = [regex]::Replace((Read-RepoFile 'ModAPI\Actors\Models\ActorModels.cs'), '(?m)^using [^\r\n]+\r?\n', '')
    $lifetimeModels += [regex]::Replace($dispatchSource, '(?m)^using [^\r\n]+\r?\n', '')
    Add-Type -TypeDefinition ('namespace LifetimeFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using ModAPI.Actors;' + $lifetimeModels + $lifetimeFixture + 'public sealed partial class CharacterLifetimeContractFixture {' + $lifetimeMethods + '}}')
    [LifetimeFixture.CharacterLifetimeContractFixture]::Verify()
    $script:contractCount += [LifetimeFixture.CharacterLifetimeContractFixture]::Count
    foreach ($characterEvent in @('SyntheticCharacterCreated', 'SyntheticCharacterUnloaded', 'EffectApplied', 'EffectRemoved', 'DataChanged')) {
        Assert-Contains ('character subscriber isolation: ' + $characterEvent) $characterSystemImpl ('SubscriberDispatch.Invoke\(' + $characterEvent + ',') 'Character callbacks must survive another subscriber throwing.'
    }
    Assert-Contains 'live unregistration subscriber isolation' $sharedRuntime 'SubscriberDispatch.Invoke\(OnUnregistered,' 'Live unregistration must deliver to every subscriber.'
    Assert-Contains 'synthetic unregistration subscriber isolation' (Read-RepoFile 'ShelteredAPI\Characters\Models\SyntheticCharacterProxy.cs') 'SubscriberDispatch.Invoke\(OnUnregistered,' 'Synthetic unregistration must deliver to every subscriber.'
} catch {
    $failures.Add('character lifetime runtime contract: ' + $_.Exception.Message)
}

try {
    $cookingMethods = (Read-ContractMethod $shelteredCooking 'private static bool IsAvailable(') + (Read-ContractMethod $shelteredCooking 'private static string ResolveUnavailableReason(') + (Read-ContractMethod $shelteredCooking 'private static void ExecuteCraft(')
    Add-Type -TypeDefinition ('namespace CookingFixture { using System;' + (Read-RepoFile 'tools\Cooking.ContractFixture.cs') + 'public static partial class CookingContractFixture {' + $cookingMethods + '}}')
    [CookingFixture.CookingContractFixture]::Verify()
    $script:contractCount += [CookingFixture.CookingContractFixture]::Count
} catch {
    $failures.Add('cooking availability runtime contract: ' + $_.Exception.Message)
}

try {
    $saveOverwrite = (Read-ContractMethod $saveRegistry 'public SaveEntry OverwriteSave(') + (Read-ContractMethod $saveRegistry 'internal SaveEntry OverwriteSave(')
    $saveOverwrite = $saveOverwrite.Replace('if (!TryWriteEntryFile(entry.absoluteSlot, xmlBytes, out long size, out uint crc))', 'long size; uint crc; if (!TryWriteEntryFile(entry.absoluteSlot, xmlBytes, out size, out crc))')
    $saveEventsSources = @($dispatchSource, (Read-RepoFile 'ShelteredAPI\Saves\Events.cs')) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r?\n', '') }
    Add-Type -TypeDefinition ('namespace SaveFixture { using System; using System.Reflection; using ModAPI.Core;' + ($saveEventsSources -join [Environment]::NewLine) + (Read-RepoFile 'tools\SaveEvents.ContractFixture.cs') + 'namespace ShelteredAPI.Saves { public sealed partial class SaveEventsContractFixture {' + $saveOverwrite + '}}}')
    [SaveFixture.ShelteredAPI.Saves.SaveEventsContractFixture]::Verify()
    $script:contractCount += [SaveFixture.ShelteredAPI.Saves.SaveEventsContractFixture]::Count
} catch {
    $failures.Add('save lifecycle runtime contract: ' + $_.Exception.Message)
}

try {
    $runtimeUiSources = @((Read-RepoFile 'ShelteredAPI\UI\Internal\Runtime\RuntimeUiRegistry.cs'), (Read-RepoFile 'ShelteredAPI\UI\Internal\Runtime\UIRuntimeServiceHelper.cs')) | ForEach-Object { [regex]::Replace($_, '(?m)^using [^\r\n]+\r*\n', '') }
    Add-Type -TypeDefinition ('namespace UiFixture { using System; using System.Collections.Generic; using UnityEngine; using ModAPI.Core;' + ($runtimeUiSources -join [Environment]::NewLine) + (Read-RepoFile 'tools\RuntimeUi.ContractFixture.cs') + '}')
    [UiFixture.ShelteredAPI.UI.Internal.Runtime.RuntimeUiContractFixture]::Verify()
    $script:contractCount += [UiFixture.ShelteredAPI.UI.Internal.Runtime.RuntimeUiContractFixture]::Count
} catch {
    $failures.Add('runtime UI cleanup contract: ' + $_.Exception.Message)
}

try {
    $scenarioModeModels = @('public enum ScenarioBaseGameMode', 'public class ScenarioDefinition', 'public class ScenarioModeAvailabilityDefinition', 'public class ScenarioSelectionRulesDefinition') | ForEach-Object { Read-ContractMethod $scenarioDefinitionModel $_ }
    $scenarioCreate = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Scenarios\Public\ShelteredScenarioAuthoring.cs') 'public static ScenarioDefinition CreateDefinition(ScenarioBaseGameMode'
    Add-Type -TypeDefinition ('namespace ScenarioAuthoringFixture { using System; using System.Collections.Generic;' + ($scenarioModeModels -join [Environment]::NewLine) + (Read-RepoFile 'tools\ScenarioAuthoring.ContractFixture.cs') + 'public static partial class ScenarioAuthoringContractFixture {' + $scenarioCreate + '}}')
    [ScenarioAuthoringFixture.ScenarioAuthoringContractFixture]::Verify()
    $script:contractCount += [ScenarioAuthoringFixture.ScenarioAuthoringContractFixture]::Count
} catch {
    $failures.Add('scenario base mode runtime contract: ' + $_.Exception.Message)
}

try {
    $objectPanelRegistry = Read-RepoFile 'ShelteredAPI\UI\Internal\Runtime\RuntimeObjectPanelRegistry.cs'
    $objectPanelRegistry = $objectPanelRegistry.Substring(0, $objectPanelRegistry.IndexOf('    internal sealed class RuntimeObjectPanelInteraction')) + '}'
    $objectPanelRegistry = [regex]::Replace($objectPanelRegistry, '(?m)^using [^\r\n]+\r?\n', '')
    Add-Type -TypeDefinition ('namespace ObjectPanelFixture { using System; using System.Collections.Generic; using System.Text; using ModAPI.Core; using ShelteredAPI.Content; using ShelteredAPI.Interactions; using ShelteredAPI.UI.Runtime;' + $objectPanelRegistry + (Read-RepoFile 'tools\ObjectPanel.ContractFixture.cs') + '}')
    [ObjectPanelFixture.ShelteredAPI.UI.Internal.Runtime.ObjectPanelContractFixture]::Verify()
    $script:contractCount += [ObjectPanelFixture.ShelteredAPI.UI.Internal.Runtime.ObjectPanelContractFixture]::Count
} catch {
    $failures.Add('object panel registration runtime contract: ' + $_.Exception.Message)
}

try {
    $transpilerSource = Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspiler.cs'
    $transpilerSelection = (Read-ContractMethod $transpilerSource 'public FluentTranspiler FindSequence(SearchMode mode, params Func<CodeInstruction, bool>[] predicates)') + (Read-ContractMethod $transpilerSource 'public bool TryFindSequence(')
    $transpilerSelection = $transpilerSelection.Replace('$"Predicate sequence not found: length {length}"', '"Predicate sequence not found: length " + length')
    $callPredicate = Read-ContractMethod $transpilerSource 'private Func<CodeInstruction, bool> BuildCallPredicate('
    $transpilerSelection += $callPredicate.Replace('if (!(instr.operand is MethodInfo method))', 'MethodInfo method = instr.operand as MethodInfo; if (method == null)')
    $transpilerSelection += (Read-ContractMethod $transpilerSource 'public int CaptureLocalIndex(') + (Read-ContractMethod $transpilerSource 'public FluentTranspiler MatchLoadLocal(')
    $localLoad = (Read-ContractMethod $transpilerSource 'public FluentTranspiler CaptureLocal(') + (Read-ContractMethod $transpilerSource 'private OpCode GetLdlocOpCode(')
    $localLoad = $localLoad.Replace('if (int.TryParse(localIndexOrName, out int index))', 'int index; if (int.TryParse(localIndexOrName, out index))')
    $localLoad = [regex]::Replace($localLoad, '\$"CaptureLocal could not resolve local name [^\r\n]+', '"CaptureLocal could not resolve a local name: local variable names " +')
    $transpilerSelection += $localLoad
    $transpilerSelection += (Read-ContractMethod $transpilerSource 'public int LabelToIndex(') + (Read-ContractMethod $transpilerSource 'private void InvalidateLabelIndexCache(') + (Read-ContractMethod $transpilerSource 'private void RebuildLabelIndexCache(')
    $transpilerFeatures = Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspiler_Features.cs'
    $transpilerSelection += (Read-ContractMethod $transpilerFeatures 'public FluentTranspiler MatchEither(') + (Read-ContractMethod $transpilerFeatures 'public FluentTranspiler MatchWithGap(')
    $transpilerSelection += (Read-ContractMethod $transpilerSource 'private struct StackExpectation') + (Read-ContractMethod $transpilerFeatures 'private struct StackDeltaExpectation') + (Read-ContractMethod $transpilerFeatures 'public FluentTranspiler ExpectStack(') + (Read-ContractMethod $transpilerFeatures 'public FluentTranspiler EnsureStack(')
    $transpilerSelection = $transpilerSelection.Replace('$"MatchWithGap: End pattern not found within {maxGap} instructions of start."', '"MatchWithGap: End pattern not found within " + maxGap + " instructions of start."')
    $shelteredPatternSource = Read-RepoFile 'ShelteredAPI\Harmony\ShelteredPatterns.cs'
    $shelteredPatternMethods = (Read-ContractMethod $shelteredPatternSource 'public static FluentTranspiler MatchUILocalization(') + (Read-ContractMethod $shelteredPatternSource 'public static FluentTranspiler MatchLog(')
    $harmonyFixtureAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $RepoRoot 'mods\0Harmony\Assemblies\0Harmony.dll'))
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ('namespace TranspilerSelectionFixture { using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using ModAPI.Core;' + (Read-RepoFile 'tools\TranspilerSelection.ContractFixture.cs') + 'public partial class FluentTranspiler {' + $transpilerSelection + '} public static partial class ShelteredPatterns {' + $shelteredPatternMethods + '}}')
    [TranspilerSelectionFixture.TranspilerSelectionContractFixture]::Verify()
    $script:contractCount += [TranspilerSelectionFixture.TranspilerSelectionContractFixture]::Count
} catch {
    $failures.Add('transpiler selection runtime contract: ' + $_.Exception.Message)
}

try {
    $scenarioInventory = Read-RepoFile 'ShelteredAPI\Scenarios\Infrastructure\Runtime\ScheduledInventoryRuntimeService.cs'
    $scenarioInventoryMethods = (Read-ContractMethod $scenarioInventory 'public bool Handle(') + (Read-ContractMethod $scenarioInventory 'public bool IsSatisfied(')
    Add-Type -TypeDefinition ('namespace ScenarioInventoryFixture { using System; using System.Collections.Generic;' + (Read-RepoFile 'tools\ScenarioInventory.ContractFixture.cs') + 'public partial class ScenarioInventoryContractFixture {' + $scenarioInventoryMethods + '}}')
    [ScenarioInventoryFixture.ScenarioInventoryContractFixture]::Verify()
    $script:contractCount += [ScenarioInventoryFixture.ScenarioInventoryContractFixture]::Count
} catch {
    $failures.Add('scenario inventory runtime contract: ' + $_.Exception.Message)
}

try {
    $storyItems = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Scenarios\Infrastructure\Unity\ShelteredScenarioDefBuilder.cs') 'private static void ReplaceItemList('
    Add-Type -TypeDefinition ('namespace StoryItemsFixture { using System; using System.Collections; using System.Collections.Generic; using System.Reflection;' + (Read-RepoFile 'tools\ScenarioStoryItems.ContractFixture.cs') + 'public static partial class ScenarioStoryItemsContractFixture {' + $storyItems + '}}')
    [StoryItemsFixture.ScenarioStoryItemsContractFixture]::Verify()
    $script:contractCount += [StoryItemsFixture.ScenarioStoryItemsContractFixture]::Count
} catch {
    $failures.Add('scenario story item runtime contract: ' + $_.Exception.Message)
}

try {
    $guardRecipes = Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerGuardRecipes.cs'
    $guardRecipes = [regex]::Replace($guardRecipes, '(?m)^using [^\r\n]+\r?\n', '')
    $guardRecipes = [regex]::Replace($guardRecipes, '\$"[^"\r\n]*"', '"guard warning"')
    $guardRecipes = [regex]::Replace($guardRecipes, 'nameof\(([^)]+)\)', '"$1"')
    $guardRecipes = $guardRecipes.Replace('_transpiler.DefineLabel(out Label runOriginalLabel)', 'Label runOriginalLabel; Label skipOriginalLabel; _transpiler.DefineLabel(out runOriginalLabel)').Replace('.DefineLabel(out Label skipOriginalLabel)', '.DefineLabel(out skipOriginalLabel)')
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ('namespace GuardFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using ModAPI.Harmony;' + (Read-RepoFile 'tools\TranspilerGuard.ContractFixture.cs') + $guardRecipes + '}')
    [GuardFixture.TranspilerGuardContractFixture]::Verify()
    $script:contractCount += [GuardFixture.TranspilerGuardContractFixture]::Count
} catch {
    $failures.Add('transpiler guard runtime contract: ' + $_.Exception.Message)
}

try {
    $conditionSerializer = Read-RepoFile 'ShelteredAPI\Scenarios\Infrastructure\Serialization\ScenarioDefinitionSerializer.cs'
    $conditionGroupMethods = (Read-ContractMethod $conditionSerializer 'private static ScenarioConditionGroup ReadConditionGroup(') + (Read-ContractMethod $conditionSerializer 'private static void ReadConditionRefs(')
    $conditionGroupMethods += Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Scenarios\Application\Conditions\ScenarioConditionEvaluatorRegistry.cs') 'private bool IsGroupSatisfied('
    Add-Type -ReferencedAssemblies System.Xml,System,System.Core -TypeDefinition ('namespace ConditionGroupsFixture { using System; using System.Collections.Generic; using System.Xml;' + (Read-RepoFile 'tools\ScenarioConditionGroups.ContractFixture.cs') + 'public sealed partial class ScenarioConditionGroupsContractFixture {' + $conditionGroupMethods + '}}')
    [ConditionGroupsFixture.ScenarioConditionGroupsContractFixture]::Verify()
    $script:contractCount += [ConditionGroupsFixture.ScenarioConditionGroupsContractFixture]::Count
} catch {
    $failures.Add('scenario condition groups runtime contract: ' + $_.Exception.Message)
}

try {
    $scenarioEventRaise = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Scenarios\Registration\ScenarioEventHub.cs') 'private static void Raise(Action<CustomScenarioEventArgs> handler, CustomScenarioEventArgs args)'
    Add-Type -TypeDefinition ('namespace ScenarioEventsFixture { using System; using System.Reflection; using ModAPI.Core;' + (Read-RepoFile 'tools\ScenarioEvents.ContractFixture.cs') + [regex]::Replace($dispatchSource, '(?m)^using [^\r\n]+\r?\n', '') + 'public sealed partial class ScenarioEventsContractFixture {' + $scenarioEventRaise + '}}')
    [ScenarioEventsFixture.ScenarioEventsContractFixture]::Verify()
    $script:contractCount += [ScenarioEventsFixture.ScenarioEventsContractFixture]::Count
} catch {
    $failures.Add('scenario event subscribers runtime contract: ' + $_.Exception.Message)
}

try {
    $bulkMethod = Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspiler.cs') 'public FluentTranspiler ReplaceAllPatterns('
    $bulkMethod = [regex]::Replace($bulkMethod, '(LogTrace|AddSoftFailure|AddWarning)\(\$"[^\r\n]*\);', '$1("bulk pattern diagnostic");')
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ((Read-RepoFile 'tools\TranspilerBulk.ContractFixture.cs') + 'namespace TranspilerBulkFixture { public partial class FluentTranspiler {' + $bulkMethod + '}}')
    [TranspilerBulkFixture.TranspilerBulkContractFixture]::Verify()
    $script:contractCount += [TranspilerBulkFixture.TranspilerBulkContractFixture]::Count
} catch {
    $failures.Add('transpiler bulk pattern runtime contract: ' + $_.Exception.Message)
}

try {
    $assetSource = Read-RepoFile 'ShelteredAPI\Content\AssetLoader.cs'
    $spriteMethods = (Read-ContractMethod $assetSource 'public static Sprite LoadSprite(Assembly asm,') + (Read-ContractMethod $assetSource 'public static Sprite LoadSprite(string modRootPath,')
    Add-Type -TypeDefinition ('namespace AssetSpriteFixture { using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Reflection;' + (Read-RepoFile 'tools\AssetSprite.ContractFixture.cs') + 'public static partial class AssetLoader {' + $spriteMethods + '}}')
    [AssetSpriteFixture.AssetSpriteContractFixture]::Verify()
    $script:contractCount += [AssetSpriteFixture.AssetSpriteContractFixture]::Count
} catch {
    $failures.Add('sprite cache runtime contract: ' + $_.Exception.Message)
}

try {
    $zeroMethod = Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\UnityPatterns.cs') 'public static FluentTranspiler ReplaceAllVectorZero('
    $zeroMethod = [regex]::Replace($zeroMethod, '\$"[^"\r\n]*"', '"Expected a vector type"')
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ('namespace UnityZeroFixture { using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using HarmonyLib;' + (Read-RepoFile 'tools\UnityZero.ContractFixture.cs') + 'public static class UnityPatterns {' + $zeroMethod + '}}')
    [UnityZeroFixture.UnityZeroContractFixture]::Verify()
    $script:contractCount += [UnityZeroFixture.UnityZeroContractFixture]::Count
} catch {
    $failures.Add('Unity vector-zero runtime contract: ' + $_.Exception.Message)
}

try {
    $receiverSource = Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerRecipeValidation.cs'
    $receiverMethods = ''
    foreach ($signature in @('internal static bool ValidateStaticMethod(', 'internal static bool ValidateReturnTypeAssignable(', 'internal static bool ValidateReplacementCallSignature(', 'internal static bool ValidateHookCanReceiveOriginalArguments(', 'private static Type[] GetCallStackInputTypes(', 'private static Type[] GetEnclosingArgumentTypes(', 'private static bool IsStackAssignable(', 'private static Type NormalizeByRef(', 'private static bool IsInt32StackType(', 'private static string FormatType(', 'private static void Warn(')) {
        $receiverMethods += Read-ContractMethod $receiverSource $signature
    }
    $compatSource = Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerCompatibilityExtensions.cs'
    $receiverCompat = ''
    foreach ($signature in @('internal static bool IsCompatibleCallReplacement(', 'private static Type[] BuildExpectedReplacementParameters(', 'private static bool IsStackParameterCompatible(', 'private static bool IsReturnCompatible(', 'private static bool IsInt32StackType(', 'private static string FormatType(')) {
        $receiverCompat += Read-ContractMethod $compatSource $signature
    }
    $receiverMethods = [regex]::Replace($receiverMethods, '\$"[^"\r\n]*"', '"receiver diagnostic"')
    Add-Type -TypeDefinition ('namespace ReceiverFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Reflection.Emit;' + (Read-RepoFile 'tools\TranspilerReceiver.ContractFixture.cs') + 'public static class FluentTranspilerRecipeValidation {' + $receiverMethods + '} public static class FluentTranspilerCompatibilityExtensions {' + $receiverCompat + '}}')
    [ReceiverFixture.TranspilerReceiverContractFixture]::Verify()
    $script:contractCount += [ReceiverFixture.TranspilerReceiverContractFixture]::Count
} catch {
    $failures.Add('struct receiver runtime contract: ' + $_.Exception.Message)
}

try {
    $selectionSource = Read-RepoFile 'ShelteredAPI\UI\Internal\Spine\SpineSelectionWidgetBuilder.cs'
    $selectionMethods = (Read-ContractMethod $selectionSource 'public static GameObject CreateEnumWidget(') + (Read-ContractMethod $selectionSource 'public static GameObject CreateChoiceWidget(')
    Add-Type -TypeDefinition ('namespace SpineSelectionFixture { using System; using System.Collections.Generic; using System.Linq;' + (Read-RepoFile 'tools\SpineSelection.ContractFixture.cs') + 'public static class SpineSelectionWidgetBuilder {' + $selectionMethods + '}}')
    [SpineSelectionFixture.SpineSelectionContractFixture]::Verify()
    $script:contractCount += [SpineSelectionFixture.SpineSelectionContractFixture]::Count
} catch {
    $failures.Add('setting selection runtime contract: ' + $_.Exception.Message)
}

try {
    $setterSource = Read-RepoFile 'ShelteredAPI\UI\Internal\Spine\SpineWidgetRuntime.cs'
    $setterMethods = (Read-ContractMethod $setterSource 'public static bool TryApplyValue(') + (Read-ContractMethod $setterSource 'private static bool SetValue(')
    $setterMethods = [regex]::Replace($setterMethods, '\$"[^"\r\n]*"', '"setter diagnostic"')
    Add-Type -IgnoreWarnings -TypeDefinition ('namespace SpineSetterFixture { using System;' + (Read-RepoFile 'tools\SpineSetter.ContractFixture.cs') + 'public static class SpineWidgetRuntime {' + $setterMethods + '}}')
    [SpineSetterFixture.SpineSetterContractFixture]::Verify()
    $script:contractCount += [SpineSetterFixture.SpineSetterContractFixture]::Count
} catch {
    $failures.Add('setting setter runtime contract: ' + $_.Exception.Message)
}

try {
    $keySource = Read-RepoFile 'ShelteredAPI\Content\ContentInjector.cs'
    $keyMethods = (Read-ContractMethod $keySource 'private static string BuildGeneratedLocalizationKey(') + (Read-ContractMethod $keySource 'private static string ResolveItemIdSegment(') + (Read-ContractMethod $keySource 'private static string SanitizeKeyPart(')
    $keyMethods = $keyMethods.Replace('$"shelteredapi.{SanitizeKeyPart(modId)}.{SanitizeKeyPart(itemId)}.{suffix}"', '"shelteredapi." + SanitizeKeyPart(modId) + "." + SanitizeKeyPart(itemId) + "." + suffix')
    Add-Type -TypeDefinition ('namespace ContentKeyFixture { using System; using System.Globalization;' + (Read-RepoFile 'tools\ContentKey.ContractFixture.cs') + 'public static partial class ContentKeyContractFixture {' + $keyMethods + '}}')
    [ContentKeyFixture.ContentKeyContractFixture]::Verify()
    $script:contractCount += [ContentKeyFixture.ContentKeyContractFixture]::Count
} catch {
    $failures.Add('content localization key runtime contract: ' + $_.Exception.Message)
}

try {
    $recipeMethod = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Content\ContentInjector.cs') 'private static void InjectRecipes('
    $recipeMethod = [regex]::Replace($recipeMethod, '\$"[^"\r\n]*"', '"recipe diagnostic"')
    $recipeMethod = $recipeMethod.Replace('def.NormalizeLegacyFields();', 'ItemManager.ItemType resultType; ItemManager.ItemType ingType; List<CraftingManager.Recipe> inspector; def.NormalizeLegacyFields();').Replace('out var resultType', 'out resultType').Replace('out var ingType', 'out ingType').Replace('out List<CraftingManager.Recipe> inspector', 'out inspector')
    Add-Type -TypeDefinition ('namespace ContentRecipeFixture { using System; using System.Collections.Generic;' + (Read-RepoFile 'tools\ContentRecipe.ContractFixture.cs') + 'public static partial class ContentRecipeContractFixture {' + $recipeMethod + '}}')
    [ContentRecipeFixture.ContentRecipeContractFixture]::Verify()
    $script:contractCount += [ContentRecipeFixture.ContentRecipeContractFixture]::Count
} catch {
    $failures.Add('content recipe ingredients runtime contract: ' + $_.Exception.Message)
}

try {
    $boundClass = Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerRangeCheckRecipes.cs') 'public sealed class FluentBoundCheckSelection'
    $boundClass = [regex]::Replace($boundClass, '\$"[^"\r\n]*"', '"bound diagnostic"')
    $boundClass = $boundClass.Replace('nameof(ReplaceBoundWithCall)', '"ReplaceBoundWithCall"')
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ('namespace BoundReplacementFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Reflection.Emit; using HarmonyLib;' + (Read-RepoFile 'tools\BoundReplacement.ContractFixture.cs') + $boundClass + '}')
    [BoundReplacementFixture.BoundReplacementContractFixture]::Verify()
    $script:contractCount += [BoundReplacementFixture.BoundReplacementContractFixture]::Count
} catch {
    $failures.Add('normalized bound replacement runtime contract: ' + $_.Exception.Message)
}

try {
    $genericValidation = Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerRecipeValidation.cs') 'internal static bool ValidateStaticMethod('
    $genericValidation = [regex]::Replace($genericValidation, '\$"[^"\r\n]*"', '"generic diagnostic"')
    $genericUtility = (Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerRecipeValidation.cs') 'internal static bool IsStaticParameterlessValueProvider(') + (Read-ContractMethod (Read-RepoFile 'ModAPI\Harmony\Transpilers\FluentTranspilerRecipeValidation.cs') 'internal static bool IsCompatibleUnaryWrapper(')
    $genericCompat = $receiverCompat + (Read-ContractMethod $compatSource 'internal static bool IsCompatibleConstantReplacement(')
    $genericPrelude = 'public sealed class FluentTranspiler {} public static class FluentTranspilerFormatting { public static string FormatMethod(MethodInfo method) { return method.Name; }}'
    Add-Type -TypeDefinition ('namespace GenericHooksFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection;' + $genericPrelude + (Read-RepoFile 'tools\GenericHooks.ContractFixture.cs') + 'public static class FluentTranspilerRecipeValidation { private static void Warn(FluentTranspiler t, string message) {}' + $genericValidation + '} public static class FluentRecipeUtility {' + $genericUtility + '} public static class FluentTranspilerCompatibilityExtensions {' + $genericCompat + '}}')
    [GenericHooksFixture.GenericHooksContractFixture]::Verify()
    $script:contractCount += [GenericHooksFixture.GenericHooksContractFixture]::Count
} catch {
    $failures.Add('generic hook runtime contract: ' + $_.Exception.Message)
}

try {
    $booleanDefaults = (Read-ContractMethod $receiverSource 'internal static bool CanEmitDefaultValue(') + (Read-ContractMethod $receiverSource 'internal static CodeInstruction CreateDefaultValueInstruction(')
    $booleanPrelude = 'public enum TranspilerDiagnosticCategory { Validation } public sealed class FluentTranspiler { public void AddWarning(TranspilerDiagnosticCategory category, string value) {} } public static class FluentTranspilerFormatting { public static string FormatMethod(MethodInfo method) { return method.Name; }}'
    Add-Type -IgnoreWarnings -ReferencedAssemblies $harmonyFixtureAssembly.Location -TypeDefinition ('namespace BooleanStackFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Reflection.Emit; using HarmonyLib;' + $booleanPrelude + (Read-RepoFile 'tools\BooleanStack.ContractFixture.cs') + 'public static class FluentTranspilerRecipeValidation {' + $receiverMethods + $booleanDefaults + '} public static class FluentTranspilerCompatibilityExtensions {' + $receiverCompat + '}}')
    [BooleanStackFixture.BooleanStackContractFixture]::Verify()
    $script:contractCount += [BooleanStackFixture.BooleanStackContractFixture]::Count
} catch {
    $failures.Add('boolean stack runtime contract: ' + $_.Exception.Message)
}

try {
    Add-Type -TypeDefinition ('namespace ReplacementTypeIdentityFixture { using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Reflection.Emit;' + $genericPrelude + (Read-RepoFile 'tools\ReplacementTypeIdentity.ContractFixture.cs') + 'public static class FluentTranspilerCompatibilityExtensions {' + $receiverCompat + '}}')
    [ReplacementTypeIdentityFixture.ReplacementTypeIdentityContractFixture]::Verify()
    $script:contractCount += [ReplacementTypeIdentityFixture.ReplacementTypeIdentityContractFixture]::Count
} catch {
    $failures.Add('replacement type identity runtime contract: ' + $_.Exception.Message)
}

try {
    $sliderSource = Read-RepoFile 'ShelteredAPI\UI\Internal\Spine\SpineScalarWidgetBuilder.cs'
    $sliderSubmit = Read-ContractMethod (Read-ContractMethod $sliderSource 'public static GameObject CreateSliderWidget(') 'Action handleSubmit = () =>'
    $sliderHelpers = (Read-ContractMethod $sliderSource 'private static bool ShouldSnapSliderToStep(') + (Read-ContractMethod $sliderSource 'private static float ResolveSliderStep(')
    $sliderMethod = 'private static void Submit(SettingDefinition def, string text, float min, float max, bool snapToInt) { object settingsObject = null; object panel = null; UIInput valueInput = new UIInput { value = text }; Action<float> refreshDisplay = ignored => {}; ' + $sliderSubmit + '; handleSubmit(); }'
    Add-Type -TypeDefinition ('namespace SliderSubmitFixture { using System;' + (Read-RepoFile 'tools\SliderSubmit.ContractFixture.cs') + 'public static partial class SliderSubmitContractFixture {' + $sliderHelpers + $sliderMethod + '}}')
    [SliderSubmitFixture.SliderSubmitContractFixture]::Verify()
    $script:contractCount += [SliderSubmitFixture.SliderSubmitContractFixture]::Count
} catch {
    $failures.Add('slider text submission runtime contract: ' + $_.Exception.Message)
}

try {
    $keybindClass = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\UI\Spine\KeybindCaptureListener.cs') 'internal class KeybindCaptureListener'
    $keybindInput = 'namespace UnityEngine { public static class Input { public static KeybindDisplayFixture.KeyCode Pressed; public static bool GetKeyDown(KeybindDisplayFixture.KeyCode code) { return Pressed == code; } } }'
    Add-Type -TypeDefinition ($keybindInput + 'namespace KeybindDisplayFixture { using System; using System.Collections.Generic; using System.Reflection;' + (Read-RepoFile 'tools\KeybindDisplay.ContractFixture.cs') + $keybindClass + '}')
    [KeybindDisplayFixture.KeybindDisplayContractFixture]::Verify()
    $script:contractCount += [KeybindDisplayFixture.KeybindDisplayContractFixture]::Count
} catch {
    $failures.Add('keybind display runtime contract: ' + $_.Exception.Message)
}

try {
    $previewSource = Read-RepoFile 'ShelteredAPI\Scenarios\Application\Runtime\Preview\ScenarioPreviewSession.cs'
    $previewMethods = (Read-ContractMethod $previewSource 'public void Dispose(') + (Read-ContractMethod $previewSource 'private bool IsActive')
    if ($previewSource.Contains('private bool OwnsCurrentBinding')) { $previewMethods += Read-ContractMethod $previewSource 'private bool OwnsCurrentBinding' }
    Add-Type -IgnoreWarnings -TypeDefinition ('namespace PreviewOwnershipFixture { using System; using System.Collections.Generic;' + (Read-RepoFile 'tools\PreviewOwnership.ContractFixture.cs') + 'public sealed partial class ScenarioPreviewSession {' + $previewMethods + '}}')
    [PreviewOwnershipFixture.PreviewOwnershipContractFixture]::Verify()
    $script:contractCount += [PreviewOwnershipFixture.PreviewOwnershipContractFixture]::Count
} catch {
    $failures.Add('preview ownership runtime contract: ' + $_.Exception.Message)
}

try {
    $gateClass = Read-ContractMethod (Read-RepoFile 'ShelteredAPI\Scenarios\Domain\Validation\GateConditionValidationRule.cs') 'internal sealed class GateConditionValidationRule'
    Add-Type -TypeDefinition ('namespace GateFlagValidationFixture { using System; using System.Collections.Generic; using System.Linq;' + (Read-RepoFile 'tools\GateFlagValidation.ContractFixture.cs') + $gateClass + '}')
    [GateFlagValidationFixture.GateFlagValidationContractFixture]::Verify()
    $script:contractCount += [GateFlagValidationFixture.GateFlagValidationContractFixture]::Count
} catch {
    $failures.Add('gate flag validation runtime contract: ' + $_.Exception.Message)
}

if ($failures.Count -gt 0) {
    Write-Host ("ShelteredAPI contract tests failed: " + $failures.Count)
    foreach ($failure in $failures) {
        Write-Host ("FAIL`t" + $failure)
    }
    exit 1
}

Write-Host ("ShelteredAPI contract tests passed: " + $script:contractCount + " checks.")
