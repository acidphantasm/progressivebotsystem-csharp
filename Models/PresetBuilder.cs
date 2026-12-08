namespace ProgressiveBotSystem.Models;

public sealed record PresetEditorSelection(string Name, AllTierData Data, PresetType SavedType = PresetType.Override)
{
    public PresetType PresetType { get; set; } = SavedType;
    public AllTierData? Baseline { get; init; }

    public TierInnerData? GetOverrideBaseline(int tier)
    {
        return PresetType == PresetType.Override && Baseline != null
            ? Baseline.Tiers.GetValueOrDefault(tier)
            : null;
    }
}

public sealed record PresetCreationRequest(string Name, PresetType PresetType);

public class PresetItemView
{
    public string Id { get; set; }
    public string DisplayName { get; set; }
    public string Category { get; set; }
    public string CurrentDropZone { get; set; }
    public double Weight { get; set; }
    public string botType { get; set; }
    public bool IsGenerationItem { get; set; } = false;
}
