using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

// Scope fixes for Undead Legacy picture-in-picture scopes (client side only, no network packets).
public static class KatalaScope
{
	public static void Apply(Harmony harmony)
	{
		// Patched by hand, not through PatchAll, so a changed Undead Legacy only disables the fix that broke.
		TryPatch(harmony, "exposure", typeof(MinEventActionULM_StartPipScope), "Execute", typeof(ScopeExposurePatch), false);
		TryPatch(harmony, "middle click", typeof(ItemActionULM_Zoom), "ConsumeCameraFunction", typeof(ScopeMiddleClickPatch), true);
		TryPatch(harmony, "occlusion", typeof(OcclusionManager), "UpdateVisibility", typeof(ScopeOcclusionPatch), false);
	}

	private static void TryPatch(Harmony harmony, string name, Type target, string method, Type patch, bool prefix)
	{
		try
		{
			System.Reflection.MethodBase original = AccessTools.Method(target, method);
			if (original == null) throw new Exception(target.Name + "." + method + " not found");
			HarmonyMethod hm = new HarmonyMethod(patch, prefix ? "Prefix" : "Postfix");
			if (prefix) harmony.Patch(original, prefix: hm);
			else harmony.Patch(original, postfix: hm);
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Scope fix '" + name + "' disabled: " + ex.Message);
		}
	}

	public static Camera FindScopeCamera(Camera main)
	{
		if (main == null) return null;
		Transform t = main.transform.Find("WeaponScopeCamera");
		if (t == null || !t.gameObject.activeInHierarchy) return null;
		return t.GetComponent<Camera>();
	}
}

// 1. Night exposure: the scope camera's post-process layer has no volumes to read, so eye adaptation and brightness are wrong in the dark.
//    Give it the player camera's volume layer and trigger.
public static class ScopeExposurePatch
{
	public static void Postfix()
	{
		try
		{
			EntityPlayerLocal player = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
			if (player == null || player.cameraTransform == null) return;
			Transform scopeT = player.cameraTransform.Find("WeaponScopeCamera");
			if (scopeT == null) return;
			PostProcessLayer from = player.cameraTransform.GetComponent<PostProcessLayer>();
			PostProcessLayer to = scopeT.GetComponent<PostProcessLayer>();
			if (from == null || to == null) return;
			to.volumeLayer = from.volumeLayer;
			to.volumeTrigger = from.volumeTrigger != null ? from.volumeTrigger : player.cameraTransform;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Scope exposure: " + ex.Message);
		}
	}
}

// 2. Middle click: Undead Legacy changes the player's own camera field of view even when a scope camera is showing the zoom.
//    With a scope camera, step the scope's field of view instead and leave the player camera alone.
public static class ScopeMiddleClickPatch
{
	public static bool Prefix(ItemActionData _actionData, ref bool __result)
	{
		try
		{
			ItemActionULM_Zoom.ItemActionDataZoom data = _actionData as ItemActionULM_Zoom.ItemActionDataZoom;
			if (data == null || !data.hasScopeCam || data.ScopeCamera == null) return true;
			EntityAlive holder = _actionData.invData.holdingEntity;
			if (holder == null || !holder.AimingGun || data.bZoomInProgress)
			{
				__result = false;
				return false;
			}
			float narrow = Mathf.Min(data.PipZoomMin, data.PipZoomMax);
			float wide = Mathf.Max(data.PipZoomMin, data.PipZoomMax);
			if (narrow == wide)
			{
				__result = false;
				return false;
			}
			// Same stepping as the normal zoom: 5 degrees tighter each click, back to the widest view after the tightest.
			data.ScopeZoom = data.ScopeZoom <= narrow + 0.5f ? wide : Mathf.Clamp(data.ScopeZoom - 5f, narrow, wide);
			data.ScopeCamera.fieldOfView = (int)data.ScopeZoom;
			EntityPlayerLocal local = holder as EntityPlayerLocal;
			if (local != null) local.Buffs.SetCustomVar(".ScopeZoom", data.ScopeZoom, false, CVarOperation.set);
			__result = true;
			return false;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Scope middle click: " + ex.Message);
			return true;
		}
	}
}

// 3. Zombies vanishing at high magnification: Undead Legacy hides things that are outside the scope camera's view plus a margin,
//    and the part of that margin that depends on object size is not scaled for a narrow field of view.
//    After its pass, bring back hidden objects that are inside the margin once it is scaled for the scope's field of view.
public static class ScopeOcclusionPatch
{
	private const float MaxDistance = 500f;
	private const float NarrowFov = 30f;

	public static void Postfix(OcclusionManager __instance)
	{
		try
		{
			if (__instance.usedEntries == null || __instance.usedEntries.Count == 0) return;
			Camera scope = KatalaScope.FindScopeCamera(Camera.main);
			if (scope == null || scope.fieldOfView >= NarrowFov) return;

			float tanHalf = Mathf.Tan(scope.fieldOfView * 0.5f * Mathf.Deg2Rad);
			Vector3 camPos = scope.transform.position;
			Matrix4x4 viewProj = scope.projectionMatrix * scope.worldToCameraMatrix;
			Matrix4x4 view = scope.worldToCameraMatrix;

			for (LinkedListNode<OcclusionManager.OcclusionEntry> node = __instance.usedEntries.First; node != null; node = node.Next)
			{
				OcclusionManager.OcclusionEntry entry = node.Value;
				if (entry == null || entry.isVisible || entry.renderItems == null || entry.renderItemsUsed <= 0) continue;

				Renderer first = null;
				float extent = 2f;
				for (int i = 0; i < entry.renderItemsUsed; i++)
				{
					Renderer r = entry.renderItems[i].renderer;
					if (r == null) continue;
					Vector3 s = r.transform.lossyScale;
					extent = Mathf.Max(extent, Mathf.Max(s.x, Mathf.Max(s.y, s.z)));
					if (first == null && r.enabled && r.gameObject.activeInHierarchy) first = r;
				}
				if (first == null) continue;

				Vector3 pos = first.transform.position;
				float dist = (pos - camPos).magnitude;
				if (dist >= MaxDistance) continue;
				if (view.MultiplyPoint3x4(pos).z >= 2f) continue; // behind the camera (view space looks down -z)

				// Angular size of the object, expressed in screen units of the zoomed view.
				float margin = Mathf.Min(1.5f + extent / ((dist + 0.1f) * tanHalf), 6f);
				Vector3 ndc = viewProj.MultiplyPoint(pos);
				if (ndc.x < -margin || ndc.x > margin || ndc.y < -margin || ndc.y > margin) continue;

				Show(entry);
			}
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Scope occlusion: " + ex.Message);
		}
	}

	private static void Show(OcclusionManager.OcclusionEntry entry)
	{
		entry.isVisible = true;
		if (entry.light != null && entry.light.lightLOD != null) entry.light.lightLOD.SetCulled(false);
		for (int i = entry.renderItemsUsed - 1; i >= 0; i--)
		{
			OcclusionManager.RenderItem item = entry.renderItems[i];
			if (item.renderer == null) continue;
			if (item.shadowMode > ShadowCastingMode.Off) item.renderer.shadowCastingMode = item.shadowMode;
			else item.renderer.forceRenderingOff = false;
		}
	}
}
