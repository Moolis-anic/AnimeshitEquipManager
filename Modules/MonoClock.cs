using System;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Wrap-safe millisecond clock for the plugin's throttles.
	///
	/// Environment.TickCount is a signed Int32 of the machine uptime. It turns negative roughly
	/// 24.9 days after boot. Every throttle compares "now - last" against a positive interval and
	/// starts with last = 0, so once the counter is negative the comparison is always true and the
	/// throttle never fires again: discovery, reconcile and the language poll all die silently.
	///
	/// Clocks in this plugin therefore start at zero at load time. Differences stay correct across
	/// the wrap because they are computed unchecked, which is the standard tick-count idiom.
	/// </summary>
	internal static class MonoClock
	{
		private static readonly int Origin = Environment.TickCount;

		/// <summary>Milliseconds since the plugin loaded, safe to diff against a zero-based last tick.</summary>
		internal static int Now
		{
			get { return unchecked(Environment.TickCount - Origin); }
		}

		/// <summary>Raw system value, logged once at startup to confirm or rule out the wrap.</summary>
		internal static int RawTickCount
		{
			get { return Environment.TickCount; }
		}
	}
}
