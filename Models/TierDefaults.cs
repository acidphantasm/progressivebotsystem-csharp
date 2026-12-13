namespace ProgressiveBotSystem.Models;

public static class TierDefaults
{
    public static readonly (int Tier, int PlayerMin, int PlayerMax)[] Ranges =
    [
        (1, 1, 10),
        (2, 11, 20),
        (3, 21, 30),
        (4, 31, 40),
        (5, 41, 50),
        (6, 51, 60),
        (7, 61, 100),
    ];

    public static readonly MinMax[] PmcDeltaDefaults =
    [
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
    ];

    public static readonly MinMax[] ScavDeltaDefaults =
    [
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
        new() { Min = 79, Max = 15 },
    ];

    public static readonly int[][] WeightDefaults =
    [
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
        [100, 100, 100, 100, 100, 100, 100],
    ];
}
