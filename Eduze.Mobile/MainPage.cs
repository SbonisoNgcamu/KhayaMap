using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Globalization;
namespace Eduze.Mobile;
public sealed class MainPage : ContentPage
{
    const string Base = "https://eduze-api-hubcfmawbjf0dahr.southafricanorth-01.azurewebsites.net";
    readonly HttpClient http = new() { BaseAddress = new Uri(Base), Timeout = TimeSpan.FromSeconds(30) };
    readonly Color purple = Color.FromArgb("#6334C8"), ink = Color.FromArgb("#211747");
    readonly VerticalStackLayout body = new() { Padding = 18, Spacing = 12 };
    readonly Label status = new() { TextColor = Color.FromArgb("#514A69") };
    string? token;
    string[] roles = [];
    bool busy;
    string location = "", maxRent = "";
    int page = 1;
    public MainPage()
    {
        BackgroundColor = Color.FromArgb("#FAF9FF");
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        var header = new Label { Text = "eduze.", FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = purple, Margin = new Thickness(18,12) };
        grid.Add(header,0,0);
        grid.Add(new ScrollView { Content = body },0,1);
        var nav = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, Padding = 5, BackgroundColor = Colors.White };
        var tabs = new (string,Func<Task>)[] { ("Explore",Explore),("Map",Map),("Saved",Saved),("Profile",Profile) };
        for(int i=0;i<tabs.Length;i++) nav.Add(Button(tabs[i].Item1,tabs[i].Item2),i,0);
        grid.Add(nav,0,2); Content = grid;
    }
    protected override async void OnAppearing() { base.OnAppearing(); if(body.Children.Count==0) await Run(Explore); }
    Label Text(string value,int size=16) => new() { Text=value, FontSize=size, TextColor=ink };
    Button Button(string title,Func<Task> action) { var b=new Button { Text=title, BackgroundColor=purple, TextColor=Colors.White, CornerRadius=12, FontSize=13 }; b.Clicked+=async (_,_)=>await Run(action); return b; }
    async Task Run(Func<Task> action) { if(busy)return; busy=true; try { await action(); } catch(Exception e) { status.Text=e is HttpRequestException ? "Request failed. Check your connection or account permissions." : "Unable to complete this action. Please try again."; } finally { busy=false; } }
    void Screen(string title) { body.Children.Clear(); body.Children.Add(Text(title,26)); status.Text=""; body.Children.Add(status); }
    void Add(View v)=>body.Children.Add(v);
    Entry Field(string hint,string value="",bool password=false) { var e=new Entry { Placeholder=hint, Text=value, IsPassword=password, TextColor=ink, BackgroundColor=Colors.White }; Add(e); return e; }
    static string S(JsonElement e,string key) => e.ValueKind==JsonValueKind.Object && e.TryGetProperty(key,out var v) && v.ValueKind!=JsonValueKind.Null ? v.ToString() : "";
    static long N(JsonElement e,string key)=>long.TryParse(S(e,key),out var n)?n:0;
    static IEnumerable<JsonElement> Items(JsonElement e,string key="items") => e.ValueKind==JsonValueKind.Object && e.TryGetProperty(key,out var a)&&a.ValueKind==JsonValueKind.Array?a.EnumerateArray().ToArray():[];
    async Task<JsonElement> Api(string path,HttpMethod? method=null,object? data=null)
    {
        using var req=new HttpRequestMessage(method??HttpMethod.Get,"/api/v1/"+path);
        if(token!=null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(data!=null)req.Content=JsonContent.Create(data);
        using var res=await http.SendAsync(req);
        if(res.StatusCode==System.Net.HttpStatusCode.Unauthorized && token!=null){token=null;roles=[];}
        if(!res.IsSuccessStatusCode)throw new HttpRequestException("API request failed",null,res.StatusCode);
        var raw=await res.Content.ReadAsStringAsync();
        if(string.IsNullOrWhiteSpace(raw))return default;
        using var doc=JsonDocument.Parse(raw);return doc.RootElement.Clone();
    }
    string Query()=>"?location="+Uri.EscapeDataString(location)+(string.IsNullOrWhiteSpace(maxRent)?"":"&maxRent="+Uri.EscapeDataString(maxRent))+"&page="+page;
    async Task Explore()
    {
        Screen("Find your next home");
        var area=Field("Town or suburb",location);var rent=Field("Maximum monthly rent (R)",maxRent);rent.Keyboard=Keyboard.Numeric;
        Add(Button("Search",async()=>{location=area.Text??"";maxRent=rent.Text??"";page=1;await Explore();}));
        var result=await Api("listings"+Query());status.Text=S(result,"totalCount")+" places found";
        foreach(var item in Items(result)){
            var id=N(item,"propertyId");Add(Text(S(item,"title"),21));Add(Text(S(item,"area")+" · R"+S(item,"monthlyRent")+" / month"));Add(Text(S(item,"bedrooms")+" bedrooms · "+S(item,"accommodationType")));
            Add(Button("View accommodation",()=>Details(id)));
        }
        if(page>1)Add(Button("Previous page",async()=>{page--;await Explore();}));
        if(N(result,"totalCount")>page*N(result,"pageSize"))Add(Button("Next page",async()=>{page++;await Explore();}));
    }
    async Task Map()
    {
        Screen("Explore the map");var result=await Api("listings"+Query());
        var pins=JsonSerializer.Serialize(Items(result,"markers").Select(x=>new {lat=S(x,"latitude"),lon=S(x,"longitude"),title=S(x,"title"),rent=S(x,"monthlyRent")}));
        var html="""<!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css"><script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script></head><body style="margin:0"><div id="map" style="height:100vh"></div><script>const map=L.map('map').setView([-29.85,31.02],11);L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{attribution:'&copy; OpenStreetMap contributors',maxZoom:19}).addTo(map);const pins=__PINS__;const bounds=[];for(const p of pins){const xy=[Number(p.lat),Number(p.lon)];if(!xy.every(Number.isFinite))continue;const label=document.createElement('div');label.textContent=p.title+' — R'+p.rent;L.marker(xy).addTo(map).bindPopup(label);bounds.push(xy);}if(bounds.length)map.fitBounds(bounds,{maxZoom:15,padding:[20,20]});</script></body></html>""".Replace("__PINS__",pins);
        var map=new WebView { HeightRequest=460, Source=new HtmlWebViewSource { Html=html } };map.Navigating+=(_,e)=>{if(e.Url.StartsWith("http",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};Add(map);
        status.Text="Published accommodation pins";
        foreach(var item in Items(result,"markers")){var id=N(item,"propertyId");Add(Button(S(item,"title")+" · R"+S(item,"monthlyRent"),()=>Details(id)));}
    }
    async Task Details(long id)
    {
        Screen("Accommodation");var d=await Api("listings/"+id);Add(Text(S(d,"title"),24));Add(Text(S(d,"area")));Add(Text(S(d,"description")));
        foreach(var img in Items(d,"images")){if(Uri.TryCreate(new Uri(Base),S(img,"url"),out var uri)&&uri.Host==new Uri(Base).Host&&uri.Scheme=="https")Add(new Image{Source=ImageSource.FromUri(uri),HeightRequest=200,Aspect=Aspect.AspectFill});}
        foreach(var u in Items(d,"units")){var uid=N(u,"id");Add(Text(S(u,"unitName"),20));Add(Text("R"+S(u,"monthlyRent")+" / month · Deposit R"+S(u,"depositAmount")));if(roles.Contains("Tenant")){Add(Button("Save",async()=>{await Api("favourites/units/"+uid,HttpMethod.Put);status.Text="Saved";}));Add(Button("Request viewing",()=>Book(uid)));}}
        Add(Button("Back to explore",Explore));
    }
    Task Book(long id)
    {
        Screen("Request a viewing");var date=new DatePicker{MinimumDate=DateTime.Today,Date=DateTime.Today.AddDays(1)};var time=new TimePicker{Time=new TimeSpan(10,0,0)};Add(date);Add(time);var note=Field("Message to landlord");
        Add(Button("Send viewing request",async()=>{var day=date.Date??DateTime.Today;var hour=time.Time??TimeSpan.Zero;var start=new DateTimeOffset(DateTime.SpecifyKind(day.Date+hour,DateTimeKind.Unspecified),TimeSpan.FromHours(2));if(start<=DateTimeOffset.Now){status.Text="Choose a future time.";return;}await Api("viewings",HttpMethod.Post,new{rentalUnitId=id,preferredStartTime=start,preferredEndTime=start.AddMinutes(30),message=note.Text});status.Text="Viewing request sent.";}));return Task.CompletedTask;
    }
    async Task Saved()
    {
        Screen("Saved homes");if(!roles.Contains("Tenant")){Add(Text("Sign in with a tenant account to save homes."));Add(Button("Sign in",Profile));return;}
        var d=await Api("favourites");foreach(var x in Items(d)){var uid=N(x,"unitId");var pid=N(x,"propertyId");Add(Text(S(x,"title")+" · R"+S(x,"monthlyRent")));if(pid>0)Add(Button("View home",()=>Details(pid)));Add(Button("Remove",async()=>{await Api("favourites/units/"+uid,HttpMethod.Delete);await Saved();}));}status.Text=S(d,"totalCount")+" saved homes";
    }
    async Task Profile()
    {
        Screen("Your account");if(token==null){var email=Field("Email");email.Keyboard=Keyboard.Email;var password=Field("Password","",true);Add(Button("Sign in",async()=>{var d=await Api("auth/login",HttpMethod.Post,new{email=email.Text,password=password.Text});password.Text="";token=S(d,"accessToken");await Profile();}));Add(Button("Create account",Register));return;}
        var me=await Api("auth/me");roles=Items(me,"roles").Select(x=>x.GetString()??"").ToArray();Add(Text(S(me,"firstName")+" "+S(me,"lastName"),23));Add(Text(S(me,"email")));Add(Text(string.Join(", ",roles)));
        if(roles.Contains("Tenant"))Add(Button("My viewings",()=>Viewings(false)));
        if(roles.Contains("Landlord")){Add(Button("My properties",Landlord));Add(Button("Viewing requests",()=>Viewings(true)));}
        if(roles.Contains("Administrator"))Add(Button("Administrator workspace",Admin));
        Add(Button("Sign out",async()=>{try{await Api("auth/logout",HttpMethod.Post);}finally{token=null;roles=[];await Profile();}}));
    }
    Task Register()
    {
        Screen("Create account");var first=Field("First name");var last=Field("Last name");var email=Field("Email");var password=Field("Strong password","",true);var type=new Picker{Title="Account type",ItemsSource=new[]{"Tenant","Landlord"},SelectedIndex=0};Add(type);
        Add(Button("Register",async()=>{await Api("auth/register",HttpMethod.Post,new{firstName=first.Text,lastName=last.Text,email=email.Text,password=password.Text,accountType=type.SelectedIndex});password.Text="";await Profile();status.Text="Account created. Sign in to continue.";}));return Task.CompletedTask;
    }
    async Task Viewings(bool landlord)
    {
        Screen("Viewings");var d=await Api(landlord?"viewings/landlord":"viewings/mine");foreach(var x in Items(d)){Add(Text(S(x,"propertyTitle")+" · "+S(x,"status")));Add(Text(S(x,"preferredStartTime")));var id=N(x,"id");var version=S(x,"version");if(S(x,"status")=="Pending"){if(landlord){Add(Button("Confirm",async()=>{await Api("viewings/"+id+"/decision",HttpMethod.Patch,new{version,decision=1});await Viewings(true);}));Add(Button("Decline",async()=>{await Api("viewings/"+id+"/decision",HttpMethod.Patch,new{version,decision=2});await Viewings(true);}));}else Add(Button("Cancel request",async()=>{await Api("viewings/"+id+"/cancel",HttpMethod.Patch,new{version});await Viewings(false);}));}}
    }
    async Task Landlord()
    {
        Screen("My properties");var d=await Api("properties/mine");
        Add(Button("Create property",CreateProperty));
        foreach(var x in Items(d)){var id=N(x,"id");Add(Button(S(x,"title")+" · "+S(x,"status"),()=>EditProperty(id)));}
    }
    Task CreateProperty()
    {
        Screen("New property");var title=Field("Property title");var description=Field("Description (at least 20 characters)");
        Add(Button("Create draft",async()=>{var d=await Api("properties",HttpMethod.Post,new{title=title.Text,description=description.Text,version="new"});await EditProperty(N(d,"propertyId"));}));return Task.CompletedTask;
    }
    static JsonElement Obj(JsonElement e,string key)=>e.TryGetProperty(key,out var v)?v:default;
    async Task EditProperty(long id)
    {
        Screen("Manage property");var d=await Api("properties/"+id);var info=Obj(d,"info");var loc=Obj(d,"location");
        Add(Text(S(d,"status")));var title=Field("Title",S(info,"title"));var desc=Field("Description",S(info,"description"));
        Add(Button("Save property details",async()=>{await Api("properties/"+id,HttpMethod.Put,new{title=title.Text,description=desc.Text,version=S(info,"version")});await EditProperty(id);}));
        var address=Field("Street address",S(loc,"addressLine1"));var area=Field("Town or suburb",S(loc,"localityText"));var lat=Field("Latitude",S(loc,"latitude"));var lon=Field("Longitude",S(loc,"longitude"));
        Add(Button("Save location",async()=>{if(!decimal.TryParse(lat.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out var latitude)||!decimal.TryParse(lon.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out var longitude)){status.Text="Enter valid coordinates.";return;}await Api("properties/"+id+"/location",HttpMethod.Put,new{version=S(loc,"version"),addressLine1=address.Text,localityText=area.Text,latitude,longitude,addressLine2=S(loc,"addressLine2"),postalCode=S(loc,"postalCode"),suburbId=N(loc,"suburbId")>0?(long?)N(loc,"suburbId"):null});await EditProperty(id);}));
        foreach(var u in Items(d,"units")){var unit=Obj(u,"details");Add(Text(S(unit,"unitName")+" · R"+S(unit,"monthlyRent")));Add(Button("Edit rental unit",()=>EditUnit(id,N(u,"id"),unit)));}
        Add(Button("Add rental unit",()=>EditUnit(id,0,default)));
        Add(Button("Upload property photo",async()=>{var file=await FilePicker.Default.PickAsync(new PickOptions{FileTypes=FilePickerFileType.Images});if(file==null)return;using var stream=await file.OpenReadAsync();using var form=new MultipartFormDataContent();form.Add(new StringContent(S(info,"version")),"version");using var photo=new StreamContent(stream);photo.Headers.ContentType=new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(file.ContentType)?"application/octet-stream":file.ContentType);form.Add(photo,"files",file.FileName);using var req=new HttpRequestMessage(HttpMethod.Post,"/api/v1/properties/"+id+"/images"){Content=form};req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);using var res=await http.SendAsync(req);res.EnsureSuccessStatusCode();await EditProperty(id);}));
        foreach(var issue in Items(d,"submissionIssues"))Add(Text(issue.ToString()));
        Add(Button("Submit for approval",async()=>{if(!await DisplayAlertAsync("Submit listing","Send this property for administrator review?","Submit","Cancel"))return;await Api("properties/"+id+"/submit",HttpMethod.Post,new{version=S(info,"version")});await EditProperty(id);}));
        Add(Button("Back to properties",Landlord));
    }
    async Task EditUnit(long id,long uid,JsonElement unit)
    {
        Screen(uid==0?"Add rental unit":"Edit rental unit");var options=await Api("properties/options");var types=Items(options,"accommodationTypes").ToArray();
        var picker=new Picker{Title="Accommodation type",ItemsSource=types.Select(x=>S(x,"name")).ToArray()};picker.SelectedIndex=Array.FindIndex(types,x=>N(x,"id")==N(unit,"accommodationTypeId"));Add(picker);
        var name=Field("Unit name",S(unit,"unitName"));var desc=Field("Description",S(unit,"description"));var rent=Field("Monthly rent",S(unit,"monthlyRent"));var deposit=Field("Deposit",uid==0?"0":S(unit,"depositAmount"));var charges=Field("Additional monthly charges",uid==0?"0":S(unit,"additionalMonthlyCharges"));var beds=Field("Bedrooms",uid==0?"1":S(unit,"bedrooms"));var baths=Field("Bathrooms",uid==0?"1":S(unit,"bathrooms"));var occupants=Field("Maximum occupants",uid==0?"1":S(unit,"maximumOccupants"));
        var furnished=new Switch{IsToggled=S(unit,"isFurnished")=="True"};Add(Text("Furnished"));Add(furnished);var available=new Switch{IsToggled=uid==0||S(unit,"isAvailable")=="True"};Add(Text("Available"));Add(available);
        Add(Button("Save rental unit",async()=>{if(picker.SelectedIndex<0||!decimal.TryParse(rent.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out var monthlyRent)||!decimal.TryParse(deposit.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out var depositAmount)||!decimal.TryParse(charges.Text,NumberStyles.Number,CultureInfo.InvariantCulture,out var additionalMonthlyCharges)||!int.TryParse(beds.Text,out var bedrooms)||!int.TryParse(baths.Text,out var bathrooms)||!int.TryParse(occupants.Text,out var maximumOccupants)){status.Text="Check the accommodation type and numeric fields.";return;}await Api("properties/"+id+"/units"+(uid==0?"":"/"+uid),uid==0?HttpMethod.Post:HttpMethod.Put,new{version=uid==0?"new":S(unit,"version"),unitName=name.Text,description=desc.Text,accommodationTypeId=N(types[picker.SelectedIndex],"id"),monthlyRent,depositAmount,additionalMonthlyCharges,bedrooms,bathrooms,maximumOccupants,isFurnished=furnished.IsToggled,isAvailable=available.IsToggled,availableFrom=string.IsNullOrEmpty(S(unit,"availableFrom"))?null:S(unit,"availableFrom"),amenityIds=Items(unit,"amenityIds").Select(x=>x.GetInt64()).ToArray()});await EditProperty(id);}));
    }
    async Task Admin(){Screen("Administrator workspace");var d=await Api("admin/dashboard");foreach(var x in d.EnumerateObject())Add(Text(x.Name+": "+x.Value));var p=await Api("admin/properties");foreach(var x in Items(p)){var id=N(x,"id");Add(Button(S(x,"title")+" · "+S(x,"status"),()=>Review(id)));}}
    async Task Review(long id){Screen("Review listing");var d=await Api("admin/properties/"+id+"/review");if(!d.TryGetProperty("property",out var p))return;var info=Obj(p,"info");Add(Text(S(info,"title"),24));Add(Text(S(info,"description")));Add(Text(S(p,"status")));var version=S(info,"version");var reason=Field("Decision reason (at least 20 characters)");if(!string.IsNullOrEmpty(version)){foreach(var decision in new[]{1,2}){var label=decision==1?"Approve":"Reject";Add(Button(label,async()=>{if((reason.Text??"").Length<20){status.Text="Enter at least 20 characters.";return;}if(!await DisplayAlertAsync(label,"Confirm this listing decision?","Confirm","Cancel"))return;await Api("admin/properties/"+id+"/moderation",HttpMethod.Patch,new{version,reason=reason.Text,decision});await Admin();}));}}}
}
