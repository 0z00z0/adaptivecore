using System.Reactive.Linq;

using NetDaemon.HassModel;

using Microsoft.Extensions.Logging;

namespace Adaptive.Activity;

/// <summary>What the activity page holds and decides. It writes nothing.</summary>
public sealed class ActivityPageModel : IDisposable
{
	private readonly IActivitySource _source;
	private readonly IReadOnlyList<ActivityCategory> _categories;
	private readonly string? _onlyItem;
	private readonly ILogger _logger;
	private readonly Func<Action, Task> _dispatch;
	private readonly HashSet<string> _chosen;

	private IReadOnlyList<ActivityReport> _held = [];
	private IReadOnlyList<ActivityReport> _inItem = [];
	private IReadOnlyList<ActivityReport> _visible = [];
	private long _shownThrough;
	private long _newest;
	private IDisposable? _beat;

	/// <param name="onlyItem">The item of an item's own page, or <c>null</c>.</param>
	/// <param name="dispatch">Runs work on the thread the page is drawn on.</param>
	public ActivityPageModel(
		IActivitySource source,
		IReadOnlyList<ActivityCategory> categories,
		string? onlyItem,
		ILogger logger,
		Func<Action, Task> dispatch)
	{
		_source = source ?? throw new ArgumentNullException(nameof(source));
		_categories = categories ?? throw new ArgumentNullException(nameof(categories));
		_onlyItem = onlyItem;
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
		_dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
		_chosen = new(categories.Where(category => !category.StartsHidden).Select(category => category.Id), StringComparer.Ordinal);
	}

	/// <summary>Raised when the record has moved: only the count of new reports changes, never the list.</summary>
	public event Action? Changed;

	public IReadOnlyList<ActivityReport> Rows => _visible;

	public IReadOnlyList<ActivityFilterChip> Chips => ActivityView.Chips(_inItem, _categories, _chosen);

	public IReadOnlyList<ActivityItemOption> Items => ActivityView.Items(_held);

	public string Item { get; private set; } = ActivityView.AllItems;

	// Sequence numbers, not a count of entries, so eviction from the record cannot skew it.
	public long Pending => _newest - _shownThrough;

	/// <summary>How many reports there are to show, before any filter a person can change.</summary>
	public int Held => _held.Count;

	public int Hidden => _held.Count - _visible.Count;

	public bool HidesByItem => Item.Length > 0;

	public bool HidesByCategory => _categories.Any(category => !_chosen.Contains(category.Id));

	public int Capacity => _source.Capacity;

	public void Start()
	{
		ShowNew();

		_beat = Observable.Interval(TimeSpan.FromSeconds(1)).SubscribeSafe(_ => OnBeat(), _logger);
	}

	/// <summary>One read, never two: a report landing between them would count as shown while absent.</summary>
	public void ShowNew()
	{
		ActivityRead read = _source.Read();

		_held = ActivityView.OfItem(read.Reports, _onlyItem);
		_shownThrough = _newest = read.Newest;

		ApplyFilter();
	}

	public void SelectItem(string? item)
	{
		Item = item ?? ActivityView.AllItems;
		ApplyFilter();
	}

	public void Toggle(string category)
	{
		if (!_chosen.Remove(category))
			_chosen.Add(category);

		ApplyFilter();
	}

	/// <summary>Every category on and every item shown, without reading the record again.</summary>
	public void ShowEverything()
	{
		Item = ActivityView.AllItems;
		_chosen.UnionWith(_categories.Select(category => category.Id));
		ApplyFilter();
	}

	public void Dispose() => _beat?.Dispose();

	private void OnBeat()
	{
		long newest = _source.Newest;

		if (newest == _newest)
			return;

		_ = _dispatch(() =>
		{
			_newest = newest;
			Changed?.Invoke();
		});
	}

	// The item narrows first; the chips then count within it. With every chip on, nothing is filtered by category.
	private void ApplyFilter()
	{
		_inItem = ActivityView.OfItem(_held, Item);
		_visible = [.. (HidesByCategory ? ActivityView.InCategories(_inItem, _chosen) : _inItem).OrderByDescending(report => report.Sequence)];
	}
}
