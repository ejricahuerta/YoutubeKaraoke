using System.Windows;
using System.Windows.Controls;

namespace YouOke.Desktop;

/// <summary>A slider with its name and its value above it.</summary>
public partial class SliderRow : UserControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(SliderRow), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), "");
    public static readonly DependencyProperty UnitProperty = Register(nameof(Unit), "%");
    public static readonly DependencyProperty MinimumProperty = Register(nameof(Minimum), 0);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 100);
    public static readonly DependencyProperty StepProperty = Register(nameof(Step), 1);

    public SliderRow() => InitializeComponent();

    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Step { get => (int)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    private static DependencyProperty Register<T>(string name, T byDefault) =>
        DependencyProperty.Register(name, typeof(T), typeof(SliderRow), new PropertyMetadata(byDefault));
}
