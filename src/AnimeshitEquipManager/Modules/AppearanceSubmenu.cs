using System;
using AnimeshitEquipManager.Localization;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;
using Il2CppDict = Il2CppSystem.Collections.Generic.Dictionary<string, EFT.UI.DynamicContextInteraction>;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Second-level appearance menu. The native submenu mechanism requires a concrete
	/// ContextInteractions instance (a raw instantiation of the abstract base throws
	/// EntryPointNotFoundException inside InteractionButtonsContainer.Redraw), so this uses the
	/// game's own BaseEmptyContextInteractions as a purely dynamic container, the same pattern
	/// the game uses for dynamic-only submenus. The level-1 entry is a native dynamic
	/// interaction; its button is captured when created, and the native SetSubInteractions
	/// builds, positions and closes the second level.
	/// </summary>
	internal static class AppearanceSubmenu
	{
		private const string LogTag = "[Menu] ";

		private static ItemUiContext _menuUiContext;
		private static EquipmentSlot _menuSlot;
		private static SimpleContextMenuButton _level1Button;

		private static BaseEmptyContextInteractions _subContext;
		private static InteractionButtonsContainer _subContainer;
		private static SimpleContextMenuButton _subParentButton;
		private static EquipmentSlot _subSlot;

		private static int _lastPointerEnterFrame = -1;
		private static int _warnCount;
		private static bool _readyLogged;

		/// <summary>
		/// Records the menu currently being built for an equipped-item right click. The level-1
		/// button is registered right after the game creates it.
		/// </summary>
		internal static void RegisterMenu(ItemUiContext uiContext, EquipmentSlot slot)
		{
			_menuUiContext = uiContext;
			_menuSlot = slot;
			_level1Button = null;
		}

		/// <summary>
		/// Remembers the native button created for the level-1 Appearance entry and shows the
		/// submenu arrow on it.
		/// </summary>
		internal static void RegisterDynamicButton(
			InteractionButtonsContainer container, string interactionId, SimpleContextMenuButton button)
		{
			if (button == null || string.IsNullOrEmpty(interactionId)) return;
			if (!interactionId.StartsWith(Patches.GearContextMenuPatch.KeyPrefix, StringComparison.Ordinal)) return;

			_level1Button = button;
			try
			{
				if (button._subMenuArrow != null)
				{
					button._subMenuArrow.gameObject.SetActive(true);
				}
			}
			catch (Exception ex)
			{
				Warn("could not enable the submenu arrow: " + ex.Message);
			}
		}

		/// <summary>
		/// Hovering the level-1 Appearance entry opens the native submenu next to it. Dynamic
		/// interactions have no native submenu flag, so the hover event is the trigger (the
		/// click callback is only a fallback).
		/// </summary>
		internal static void OnButtonPointerEnter(SimpleContextMenuButton button)
		{
			if (button == null || _level1Button == null || button != _level1Button) return;
			if (!EquipManagerPlugin.GearManagerEnabled || _menuUiContext == null) return;
			if (_lastPointerEnterFrame == Time.frameCount) return;

			_lastPointerEnterFrame = Time.frameCount;
			try
			{
				if (button._subMenuArrow != null)
				{
					button._subMenuArrow.gameObject.SetActive(true);
				}
			}
			catch { }

			SimpleContextMenu menu = _menuUiContext.ContextMenu;
			InteractionButtonsContainer container =
				menu != null ? menu._interactionButtonsContainer : null;
			ShowSubmenu(container, button, _menuUiContext, _menuSlot);
		}

		/// <summary>
		/// Fallback for a click on the level-1 entry (for example when the pointer entered the
		/// button before the menu was fully built).
		/// </summary>
		internal static void OnLevel1Clicked(ItemUiContext uiContext, EquipmentSlot slot)
		{
			if (!EquipManagerPlugin.GearManagerEnabled || uiContext == null) return;

			SimpleContextMenu menu = uiContext.ContextMenu;
			InteractionButtonsContainer container =
				menu != null ? menu._interactionButtonsContainer : null;
			SimpleContextMenuButton button = _level1Button;
			if (container == null || button == null)
			{
				Warn("level-1 button or container is not available");
				return;
			}

			ShowSubmenu(container, button, uiContext, slot);
		}

		private static void ShowSubmenu(
			InteractionButtonsContainer container,
			SimpleContextMenuButton parentButton,
			ItemUiContext uiContext,
			EquipmentSlot slot)
		{
			if (!EquipManagerPlugin.GearManagerEnabled || parentButton == null || uiContext == null) return;

			if (container == null)
			{
				SimpleContextMenu menu = uiContext.ContextMenu;
				container = menu != null ? menu._interactionButtonsContainer : null;
			}
			if (container == null)
			{
				Warn("context menu container is not available");
				return;
			}

			_lastPointerEnterFrame = Time.frameCount;

			// Reuse the submenu that is already open for the same button and slot.
			if (_subContext != null &&
				_subContainer == container &&
				_subParentButton == parentButton &&
				_subSlot == slot &&
				container._subMenu != null &&
				container._subMenu.gameObject.activeInHierarchy)
			{
				return;
			}

			CloseTrackedSubmenu();

			try
			{
				// A concrete native context: BaseEmptyContextInteractions carries working
				// implementations of the abstract ContextInteractions members that Redraw calls.
				var sub = new BaseEmptyContextInteractions(uiContext);
				Il2CppDict dict = sub._dynamicInteractions;
				if (dict == null)
				{
					dict = new Il2CppDict();
					sub._dynamicInteractions = dict;
				}
				else
				{
					dict.Clear();
				}

				AddToggle(dict, uiContext, slot, Audience.Player);
				AddToggle(dict, uiContext, slot, Audience.AI);

				_subContext = sub;
				_subContainer = container;
				_subParentButton = parentButton;
				_subSlot = slot;

				// The container anchors the submenu to the button that opened it.
				container._subMenuButton = parentButton;
				container.SetSubInteractions(sub);

				if (container._subMenu == null)
				{
					Warn("the native submenu did not open (no submenu instance after SetSubInteractions)");
				}
				else if (!_readyLogged)
				{
					_readyLogged = true;
					EquipManagerPlugin.Log?.LogInfo(
						LogTag + "appearance submenu opened natively, entries=2");
				}
			}
			catch (Exception ex)
			{
				ClearSubmenuState();
				Warn("could not open the appearance submenu: " + ex.Message);
			}
		}

		private static void AddToggle(
			Il2CppDict dict, ItemUiContext uiContext, EquipmentSlot slot, Audience audience)
		{
			string id = Patches.GearContextMenuPatch.ToggleKey(audience, slot);
			bool hidden = Visibility.IsHidden(audience, slot);
			string label = L10n.ToggleLabel(hidden, audience, slot);

			Audience capturedAudience = audience;
			EquipmentSlot capturedSlot = slot;
			Action callback = delegate
			{
				try
				{
					Visibility.Toggle(capturedAudience, capturedSlot);

					SimpleContextMenu menu = uiContext.ContextMenu;
					InteractionButtonsContainer container =
						menu != null ? menu._interactionButtonsContainer : null;
					ClearSubmenuState();
					if (container != null)
					{
						try { container.CloseSubMenu(); }
						catch { }
					}
					if (menu != null) menu.Close();
				}
				catch (Exception ex)
				{
					Warn("toggle callback failed: " + ex.Message);
				}
			};

			dict[id] = new DynamicContextInteraction(id, label, callback, null, null, null);
		}

		private static void CloseTrackedSubmenu()
		{
			InteractionButtonsContainer owner = _subContainer;
			SimpleContextMenuButton parentButton = _subParentButton;
			ClearSubmenuState();

			if (owner == null) return;
			try
			{
				if (owner._subMenuButton == parentButton)
				{
					owner.CloseSubMenu();
				}
			}
			catch { }
		}

		private static void ClearSubmenuState()
		{
			_subContext = null;
			_subContainer = null;
			_subParentButton = null;
		}

		private static void Warn(string message)
		{
			if (_warnCount >= 3) return;
			_warnCount++;
			EquipManagerPlugin.Log?.LogWarning(LogTag + message);
		}
	}
}
