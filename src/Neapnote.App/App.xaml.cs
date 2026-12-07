namespace Neapnote.App;

public partial class App : Application
{
    public App(Neapnote.Ui.Localization.CultureService culture)
    {
        InitializeComponent();
        MainThreadCulture.Follow(culture);
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new MainPage()) { Title = "neapnote" };
}
