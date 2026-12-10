using System;
using System.Reflection;
using HarmonyLib;

// Charismatic Nature "+5 to all attributes" node also applies to you, not only to allies in range.
// The other four Charismatic Nature buffs are XML in the Tweaks mod (buffs.xml); attributes need code.
// Same approach as "UL Self-Buffs" by Wolfnacht (Nexus 13644).
public static class KatalaSelfAttributes
{
	private const string Node = "skillTreeCharismaAttributes";

	public static void Apply(Harmony harmony)
	{
		MethodBase calc = typeof(ProgressionValue).GetMethod("GetCalculatedLevel", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		MethodBase ui = typeof(XUiC_ULM_SkillTreeWindow).GetMethod("UpdateAttributes", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		if (calc == null || ui == null)
		{
			Log.Warning("[KatalaQoL] Self attributes: target method not found, skipped.");
			return;
		}

		harmony.Patch(calc, null, new HarmonyMethod(typeof(KatalaSelfAttributes).GetMethod(nameof(CalcPostfix))));
		harmony.Patch(ui, null, new HarmonyMethod(typeof(KatalaSelfAttributes).GetMethod(nameof(UiPostfix))));
		Log.Out("[KatalaQoL] Self attributes: Charismatic Nature +5 applies to you.");
	}

	private static bool IsAttribute(string name)
	{
		return string.Equals(name, "strength", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "fortitude", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "dexterity", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "perception", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "intellect", StringComparison.OrdinalIgnoreCase);
	}

	private static bool HasNode(EntityAlive entity)
	{
		ProgressionValue node = entity?.Progression?.GetProgressionValue(Node);
		return node != null && node.Level > 0;
	}

	public static void CalcPostfix(ProgressionValue __instance, EntityAlive __0, ref float __result)
	{
		if (HasNode(__0) && IsAttribute(__instance.Name)) __result += 5f;
	}

	public static void UiPostfix(EntityPlayerLocal ___entityPlayer, ref int ___Strength, ref int ___Fortitude, ref int ___Dexterity, ref int ___Perception, ref int ___Intellect)
	{
		if (!HasNode(___entityPlayer)) return;
		___Strength += 5;
		___Fortitude += 5;
		___Dexterity += 5;
		___Perception += 5;
		___Intellect += 5;
	}
}
