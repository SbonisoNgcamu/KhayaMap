using System.Text.Json;
namespace Eduze.Mobile;
public sealed class MainPage : ContentPage
{
    private readonly HttpClient client = new();
    private readonly Label status = new() { Text = "Loading accommodation...", TextColor = Color.FromArgb("#514A69") };
    private readonly VerticalStackLayout results = new() { Spacing = 12 };
    public MainPage()
    {
        BackgroundColor = Color.FromArgb("#FAF9FF");
        var title = new Label { Text = "eduze.", FontSize = 38, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#6334C8") };
        var refresh = new Button { Text = "Refresh listings", BackgroundColor = Color.FromArgb("#6334C8"), TextColor = Colors.White };
        refresh.Clicked += async (_, _) => await LoadAsync();
        var explore = new Button { Text = "Explore map & sign in", BackgroundColor = Color.FromArgb("#3458DB"), TextColor = Colors.White };
        explore.Clicked += async (_, _) => await Browser.Default.OpenAsync("https://eduze-web-ejf6hqgabsd5d8aq.southafricanorth-01.azurewebsites.net", BrowserLaunchMode.SystemPreferred);
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 24, Spacing = 18, Children = { title, new Label { Text = "A place to call home.", FontSize = 22, TextColor = Color.FromArgb("#211747") }, explore, refresh, status, results } } };
    }
    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync()
    {
        try {
            status.Text = "Loading accommodation...";
            results.Children.Clear();
            using var response = await client.GetAsync("https://eduze-api-hubcfmawbjf0dahr.southafricanorth-01.azurewebsites.net/api/v1/listings");
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var items = json.RootElement.GetProperty("items");
            status.Text = items.GetArrayLength() == 0 ? "No published accommodation yet." : "Available accommodation";
            foreach (var item in items.EnumerateArray()) {
                var name = item.TryGetProperty("title", out var t) ? t.ToString() : "Accommodation";
                results.Children.Add(new Label { Text = name, FontSize = 20, TextColor = Color.FromArgb("#211747") });
            }
        } catch (Exception) { status.Text = "Unable to load listings. Please check your connection and try again."; }
    }
}
