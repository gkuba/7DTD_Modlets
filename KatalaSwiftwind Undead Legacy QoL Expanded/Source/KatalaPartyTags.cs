using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

// Party member name tags: "Name · distance" above each party member's head at any range, in the party colour.
// Works with Config/nav_objects.xml, which removes the 20 m limit on the "party" marker and moves it above the head.
public static class KatalaPartyTags
{
	public static void Apply(Harmony harmony)
	{
		try
		{
			harmony.Patch(AccessTools.Method(typeof(GUIHUDEntityName), "OnGUI"), prefix: new HarmonyMethod(typeof(PartyVanillaNamePatch), "Prefix"));
			harmony.Patch(AccessTools.Method(typeof(XUiC_OnScreenIcons.OnScreenIcon), "Update"), postfix: new HarmonyMethod(typeof(PartyTagPatch), "Postfix"));
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Party name tags disabled: " + ex.Message);
		}
	}
}

// Hide the vanilla white name over party members so the two names don't overlap. Other players keep theirs.
public static class PartyVanillaNamePatch
{
	public static bool Prefix(GUIHUDEntityName __instance)
	{
		try
		{
			EntityPlayer other = __instance.entityPlayer;
			EntityPlayerLocal me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
			Party party = me != null ? me.Party : null;
			if (other == null || party == null || !party.MemberList.Contains(other)) return true;
			if (__instance.hudTextObj != null && __instance.hudTextObj.activeSelf) __instance.hudTextObj.SetActive(false);
			return false;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Party name: " + ex.Message);
			return true;
		}
	}
}

// After the game updates a party marker: put the name in front of the distance, use the party colour,
// hide the arrow, and fade the text near the crosshair and while aiming so it doesn't block the view.
public static class PartyTagPatch
{
	private const float CenterRadius = 120f;
	private const float CenterAlpha = 0.3f;
	private const float AimAlpha = 0.12f;
	private const float FadeSpeed = 4f;

	private class State
	{
		public float fade = 1f;
		public string baseText;
		public string name;
		public string written;
	}

	private static readonly ConditionalWeakTable<XUiC_OnScreenIcons.OnScreenIcon, State> states = new ConditionalWeakTable<XUiC_OnScreenIcons.OnScreenIcon, State>();

	public static void Postfix(XUiC_OnScreenIcons.OnScreenIcon __instance, XUi xui)
	{
		try
		{
			NavObject nav = __instance.NavObject;
			if (nav == null || nav.NavObjectClass == null || nav.NavObjectClass.NavObjectClassName != "party") return;
			EntityPlayer tracked = nav.TrackedEntity as EntityPlayer;
			if (tracked == null || __instance.Sprite == null || __instance.Label == null || __instance.Transform == null) return;
			if (!__instance.Transform.gameObject.activeSelf) return;

			float target = 1f;
			EntityPlayerLocal me = xui.playerUI.entityPlayer;
			if (me != null && me.AimingGun)
			{
				target = AimAlpha;
			}
			else
			{
				Vector3 center = xui.TranslateScreenVectorToXuiVector(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
				Vector2 off = __instance.Transform.localPosition - center;
				if (off.magnitude < CenterRadius) target = CenterAlpha;
			}

			State s = states.GetValue(__instance, _ => new State());
			s.fade = Mathf.MoveTowards(s.fade, target, Time.deltaTime * FadeSpeed);

			// The label holds the distance text the game writes each frame; put the name in front of it.
			string text = __instance.Label.text;
			if (!string.IsNullOrEmpty(text) && text != s.written)
			{
				string name = tracked.PlayerDisplayName;
				if (string.IsNullOrEmpty(name)) name = tracked.EntityName;
				if (!string.IsNullOrEmpty(name))
				{
					s.baseText = text;
					s.name = name;
					s.written = name + " · " + text;
					__instance.Label.text = s.written;
				}
			}

			if (nav.UseOverrideColor) __instance.Label.color = nav.OverrideColor;
			__instance.Label.alpha = __instance.Sprite.alpha * s.fade;
			__instance.Sprite.alpha = 0f;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Party tag: " + ex.Message);
		}
	}
}
