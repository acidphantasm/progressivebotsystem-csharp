using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using MudBlazor.Charts;

namespace ProgressiveBotSystem.Web.Components;

public class PrestigeLineChart : Line<double>
{
    [Parameter]
    public int CycleLength { get; set; }

    [Parameter]
    public bool ShowPrestigeBoundaries { get; set; }

    protected override void OnParametersSet()
    {
        CustomGraphics = RenderPrestigeBoundaries;
        base.OnParametersSet();
    }

    private void RenderPrestigeBoundaries(RenderTreeBuilder builder)
    {
        if (!ShowPrestigeBoundaries || CycleLength <= 0 || ChartLabels.Length <= CycleLength)
        {
            return;
        }

        var width = _boundWidth - HorizontalStartSpace - HorizontalEndSpace;
        for (var boundary = CycleLength; boundary < ChartLabels.Length; boundary += CycleLength)
        {
            var x = HorizontalStartSpace + width * (boundary - .5) / (ChartLabels.Length - 1);
            var prestige = boundary / CycleLength;
            builder.OpenElement(0, "line");
            builder.SetKey(boundary);
            builder.AddAttribute(1, "class", "apbs-log-prestige-boundary");
            builder.AddAttribute(2, "x1", x.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(3, "x2", x.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(4, "y1", VerticalEndSpace.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(5, "y2", (_boundHeight - VerticalStartSpace).ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(6, "data-prestige", prestige);
            builder.CloseElement();

            builder.OpenElement(7, "text");
            builder.SetKey($"prestige-{prestige}");
            builder.AddAttribute(8, "class", "apbs-log-prestige-label");
            builder.AddAttribute(9, "x", (x + 5).ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(10, "y", (VerticalEndSpace + 12).ToString(CultureInfo.InvariantCulture));
            builder.AddContent(11, $"P{prestige}");
            builder.CloseElement();
        }
    }
}
