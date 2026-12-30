namespace Adaptive.Hosting;

/// <summary>Reads an address as the origin a browser compares a frame's parent against.</summary>
/// <remarks>The one reader, so a settings page and the header sent never disagree about what an address is.</remarks>
public static class EmbedOrigin
{
	/// <summary>The scheme, host and port of an http or https address; anything else is not one.</summary>
	public static bool TryRead(string? value, out string origin)
	{
		origin = string.Empty;

		if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
			|| address.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
			return false;

		// A header takes ASCII only, and a user name in the address is no part of an origin.
		string host = address.HostNameType == UriHostNameType.IPv6 ? address.Host : address.IdnHost;
		origin = address.IsDefaultPort ? $"{address.Scheme}://{host}" : $"{address.Scheme}://{host}:{address.Port}";

		return true;
	}

	/// <summary>The origin of every entry that reads as an address, in the order given, without duplicates.</summary>
	public static IReadOnlyList<string> ReadAll(IEnumerable<string?>? values)
	{
		List<string> origins = [];

		foreach (string? value in values ?? [])
			if (TryRead(value, out string origin) && !origins.Contains(origin, StringComparer.OrdinalIgnoreCase))
				origins.Add(origin);

		return origins;
	}
}
