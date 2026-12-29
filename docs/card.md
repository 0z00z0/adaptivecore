# Adaptive.Card

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

Put `@using Adaptive.Card`, `@using Adaptive.Overview` and `@using Adaptive.Hosting` in `_Imports.razor`.

One of the app's tiles on any Home Assistant dashboard. No integration, file or port: the card's script is itself the address of a dashboard resource.

```csharp
builder.Services.AddAdaptiveCard(new DashboardCardSettings
{
	ElementType = "adaptive-example-card",
	Name = () => words["CardName"],
	Description = () => words["CardDescription"],
	ItemLabel = () => words["Item"],
	Items = services => [new CardItem("kitchen", "Kitchen")]
});
// after app.UseAdaptiveApp():
app.MapAdaptiveCard();
```

| Setting | Default | |
|---|---|---|
| `ElementType`, `Name`, `Description`, `ItemLabel`, `Items` | required | `ElementType` has a hyphen and never changes once released; the texts are asked once per language |
| `ItemField` | `item` | the card's configuration field; never changes once released |
| `Address` | `item` | the card page is `{Address}/{id}/card`, a press opens `{Address}/{id}` |
| `MostBack`, `MostAhead` | 72, 48 | hours the editor offers; 0 ahead leaves the field out |
| `HasMarks` | false | offers the switch for marks in the plan |

The app writes the card page and puts `<CardButton />` on its settings page:

```razor
@page "/item/{Id}/card"
@layout CardLayout
@attribute [OpenToEveryAccount]

<CardFrame HoursBack="@HoursBack" HoursAhead="@HoursAhead" Setpoints="@Setpoints" Layout="@Layout" Missing="item is null">
	<Tile Name="@item!.Name" Address="@($"item/{Id}")" Big="..." Header="context.Header" Graph="@Build(context.Span)" />
</CardFrame>

@code {
	[Parameter] public string Id { get; set; } = "";
	[SupplyParameterFromQuery(Name = "hours_back")] public string? HoursBack { get; set; }
	[SupplyParameterFromQuery(Name = "hours_ahead")] public string? HoursAhead { get; set; }
	[SupplyParameterFromQuery] public string? Setpoints { get; set; }
	[SupplyParameterFromQuery] public string? Layout { get; set; }
}
```

- To place the card: press "Add to Home Assistant", reload the dashboard, edit it, add a card and search for its name.
- The button creates one dashboard resource and touches no other. The app updates its own at each start where it differs. A Home Assistant that keeps its resources in YAML cannot be written to, and the page says so.

Not proven against a real Home Assistant; check each before relying on it:

| What | Check | If it fails |
|---|---|---|
| A `data:` address works as a dashboard resource | press the button, reload a dashboard: the card is offered and draws, in a browser and in the Companion app on Android and iPhone | the script has to be written to `www`, which needs write access to Home Assistant's folder |
| The app may create the resource on its own token | the entry is among the dashboard resources after the press | the address has to be added by a person |
| The app may read its own slug without more permissions | the slug in the entry equals the one in the app's address | the manifest asks for `hassio_api` |
| An ordinary account sees the card (the manifest has `panel_admin: false`) | open the dashboard with an account that is not an administrator | the card says the app cannot be opened |
| Cards from two apps work on one page | two apps' cards on one dashboard, both alive after 20 minutes | the two scripts have to share one session |
| All apps have the same user, and `auth/current_user` answers it | compare the ids from two apps | a late change counts as an automation's or a person's; the value just set still decides first |
| Hourly statistics exist for battery level and power | a 14-day graph has a line older than the recorder keeps details | the graph starts where the recorder does |
