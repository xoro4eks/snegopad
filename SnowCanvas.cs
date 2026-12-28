using System.Windows;
using System.Windows.Media;

namespace Snegopad;

internal sealed class SnowCanvas : FrameworkElement
{
    private readonly SnowEngine _engine;

    public SnowCanvas(SnowEngine engine)
    {
        _engine = engine;
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    protected override void OnRender(DrawingContext dc) => _engine.Render(dc);
}
