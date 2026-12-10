using System;
using HarmonyLib;

// Opens Undead Legacy's character window on the character preview (the 3D model) instead of the outline with core stats.
// The window still has its two buttons, so you can switch to the outline any time during that visit; the next time you open it you get the preview again.
public static class KatalaCharacterPreview
{
	public static void Apply(Harmony harmony)
	{
		Type window = typeof(XUiC_ULM_CharacterFrameWindow);
		harmony.Patch(AccessTools.Method(window, "OnOpen"), postfix: new HarmonyMethod(typeof(KatalaCharacterPreview), "OpenPostfix"));
	}

	public static void OpenPostfix(XUiC_ULM_CharacterFrameWindow __instance)
	{
		try
		{
			if (__instance.currentTab == XUiC_ULM_CharacterFrameWindow.Tabs.Preview) return;
			// The same method the preview button runs: sets the tab, the preview values, the button states and renders the model.
			__instance.ToggleCharacterPreviewButton_OnPress(null, 0);
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Character preview: " + ex.Message);
		}
	}
}
