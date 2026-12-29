using System;
using UnityEngine;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// The MonoBehaviour that ticks the plugin's residual per-frame work. BepInEx 6 IL2CPP
	/// plugins are plain BasePlugin instances (no MonoBehaviour of their own), so the update
	/// loop lives on a component added through BasePlugin.AddComponent.
	/// </summary>
	public sealed class EquipDriver : MonoBehaviour
	{
		public EquipDriver(IntPtr pointer)
			: base(pointer)
		{
		}

		private void Update()
		{
			EquipManagerPlugin.Tick();
		}

		private void OnDestroy()
		{
			Visibility.Reset();
		}
	}
}
