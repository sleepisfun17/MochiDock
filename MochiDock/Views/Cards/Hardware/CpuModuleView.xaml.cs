using System.Windows.Controls;
using System.Windows.Input;

namespace MochiDock.Views.Cards.Hardware;

public partial class CpuModuleView : Grid
{
    public CpuModuleView() => InitializeComponent();
    private void ChartSpan_Click(object sender, MouseButtonEventArgs e) => HardwareModuleHelpers.ToggleChartSpan(sender, e);
    private void ChartSpan_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) => HardwareModuleHelpers.HandleChartSpanKeyDown(sender, e);
}
