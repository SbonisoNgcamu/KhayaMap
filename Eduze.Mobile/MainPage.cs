namespace Eduze.Mobile;

// Single trusted HTTPS origin; the MVC application owns authentication, validation,
// property management, moderation and all business rules.
public sealed class MainPage : ContentPage
{
    const string Origin = "https://eduze-web-ejf6hqgabsd5d8aq.southafricanorth-01.azurewebsites.net";
    readonly WebView web = new();
    readonly ActivityIndicator loading = new() { Color = Color.FromArgb("#6334C8"), IsVisible = false };
    readonly Label error = new() { TextColor = Color.FromArgb("#A52A45"), IsVisible = false, Margin = new Thickness(12,4) };
    readonly Dictionary<string, (Label Icon, Label Caption)> tabs = new();
    readonly Color purple = Color.FromArgb("#6334C8"), muted = Color.FromArgb("#68647B");
    string selected = "Explore";
    string? discoveryMode;
    string lastUrl = Origin + "/";
    public MainPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = Color.FromArgb("#FAF9FF");
        var layout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        var notice = new VerticalStackLayout { Spacing = 0, Children = { loading, error } };
        layout.Add(notice,0,0);
        web.BackgroundColor = Color.FromArgb("#FAF9FF");
        web.Navigating += Navigating;
        web.Navigated += Navigated;
        layout.Add(web,0,1);
        var nav = new Grid { BackgroundColor = Colors.White, Padding = new Thickness(6,6,6,8), ColumnSpacing = 3,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        var entries = new (string Name,string Symbol,string Route)[] { ("Explore","⌕","/Explore"), ("Map","◇","/Explore"), ("Saved","♡","/Community/Favourites"), ("Profile","◎","/Account/Profile") };
        for(int i=0;i<entries.Length;i++)
        {
            var entry=entries[i];
            var icon=new Label { Text=entry.Symbol, FontSize=27, HorizontalTextAlignment=TextAlignment.Center };
            var caption=new Label { Text=entry.Name, FontSize=12, FontAttributes=FontAttributes.Bold, HorizontalTextAlignment=TextAlignment.Center };
            tabs.Add(entry.Name,(icon,caption));
            var tile=new VerticalStackLayout { Spacing=1, Padding=new Thickness(2,3), Children={icon,caption} };
            var tap=new TapGestureRecognizer();
            tap.Tapped+=async (_,_)=>await OpenTab(entry.Name,entry.Route);
            tile.GestureRecognizers.Add(tap);
            SemanticProperties.SetDescription(tile,entry.Name);
            nav.Add(tile,i,0);
        }
        layout.Add(nav,0,2);
        Content=layout;
        Highlight("Explore");
        web.Source=lastUrl;
    }
    void Highlight(string name)
    {
        selected=name;
        foreach(var pair in tabs){var color=pair.Key==name?purple:muted;pair.Value.Icon.TextColor=color;pair.Value.Caption.TextColor=color;}
    }
    static bool Trusted(string? value) => Uri.TryCreate(value,UriKind.Absolute,out var uri) && uri.Scheme=="https" && uri.Host.Equals(new Uri(Origin).Host,StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo);
    async Task OpenTab(string name,string route)
    {
        Highlight(name);
        discoveryMode=name is "Explore" or "Map"?name:null;
        if(discoveryMode!=null && Uri.TryCreate(lastUrl,UriKind.Absolute,out var current) && current.AbsolutePath.TrimEnd('/').Equals("/Explore",StringComparison.OrdinalIgnoreCase))
        {
            await ApplyDiscoveryMode();return;
        }
        web.Source=Origin+route;
    }
    async Task ApplyDiscoveryMode()
    {
        if(discoveryMode==null)return;
        var wantList=discoveryMode=="Explore";
        // Use the site's existing toggle so Leaflet resize and list state stay in sync.
        var js="(function(){var a=document.getElementById('explore-app'),b=document.getElementById('mobile-view-toggle');if(a&&b&&a.classList.contains('show-list')!=="+(wantList?"true":"false")+")b.click();})()";
        try { await web.EvaluateJavaScriptAsync(js); } catch { /* site remains usable with its own toggle */ }
    }
    void Navigating(object? sender,WebNavigatingEventArgs e)
    {
        if(!Trusted(e.Url)){e.Cancel=true;return;}
        loading.IsVisible=loading.IsRunning=true;error.IsVisible=false;
    }
    async void Navigated(object? sender,WebNavigatedEventArgs e)
    {
        loading.IsVisible=loading.IsRunning=false;
        if(e.Result!=WebNavigationResult.Success){error.Text="Unable to load Find My Space. Tap a navigation tab to retry.";error.IsVisible=true;return;}
        if(!Trusted(e.Url))return;
        lastUrl=e.Url;
        var path=new Uri(e.Url).AbsolutePath;
        if(path.StartsWith("/Explore",StringComparison.OrdinalIgnoreCase))
        {
            Highlight(discoveryMode??"Map");await ApplyDiscoveryMode();
        }
        else if(path.StartsWith("/Community/Favourites",StringComparison.OrdinalIgnoreCase))Highlight("Saved");
        else if(path.StartsWith("/Account",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/Admin",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/Landlord",StringComparison.OrdinalIgnoreCase))Highlight("Profile");
    }
    protected override bool OnBackButtonPressed()
    {
        if(web.CanGoBack){web.GoBack();return true;}
        return base.OnBackButtonPressed();
    }
}
