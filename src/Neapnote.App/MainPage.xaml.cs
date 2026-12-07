namespace Neapnote.App;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        blazorWebView.BlazorWebViewInitialized += (_, e) => WebViewHost.Initialize(e.WebView);
        blazorWebView.UrlLoading += (_, e) => WebViewHost.OnUrlLoading(e);
    }
}
