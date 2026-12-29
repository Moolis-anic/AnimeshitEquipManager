using System.ComponentModel;

namespace AnimeshitEquipManager
{
	/// <summary>
	/// Tag object recognized by ConfigurationManager / BetterBepInEx by its type name.
	/// ConfigurationManager copies matching fields (Order, IsAdvanced, ...) onto the setting
	/// entry, so a named class with the exact name is required; an anonymous object is ignored.
	/// </summary>
	internal sealed class ConfigurationManagerAttributes
	{
#pragma warning disable 0649 // fields are read by ConfigurationManager through reflection
		public int? Order;
		public bool? IsAdvanced;
		public bool? Browsable;
		public bool? ReadOnly;
		public bool? HideDefaultButton;
		public bool? HideSettingName;
		public string DispName;
		public string Category;
		public string Description;
#pragma warning restore 0649
	}

	/// <summary>
	/// Builds the ConfigDescription tag list for a localized setting: display name, category
	/// and description are overridden by component-model attributes, so the config definition
	/// itself can stay a stable ASCII section/key while the settings page shows localized text.
	/// </summary>
	internal static class ConfigTags
	{
		internal static object[] Build(
			string displayName, string category, string description, int order, bool advanced)
		{
			return new object[]
			{
				new DisplayNameAttribute(displayName ?? string.Empty),
				new CategoryAttribute(category ?? string.Empty),
				new DescriptionAttribute(description ?? string.Empty),
				new ConfigurationManagerAttributes
				{
					Order = order,
					IsAdvanced = advanced,
				},
			};
		}
	}
}
