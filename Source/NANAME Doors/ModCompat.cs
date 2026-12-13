using HarmonyLib;
using Verse;

namespace NanameDoors;

public static class ModCompat
{
	public static class DiagonalWalls
	{
		public static readonly string PackageId = "chv.DiagonalWalls2".ToLowerInvariant();

		public static readonly bool Active = ModsConfig.IsActive(PackageId);
	}
	
	public static class MaterialSubMenu
	{
		public static readonly bool Active =
			ModsConfig.IsActive("cedaro.material.submenu") || ModsConfig.IsActive("WSP.GroupedBuildings");
	}

	public static class NanameWalls
	{
		public static readonly bool Active = ModsConfig.IsActive("OELS.NanameWalls");
		public static readonly bool groupNanameWalls;

		static NanameWalls()
		{
			if (!Active) return;
			var mod = AccessTools.DeclaredPropertyGetter("NanameWalls.NanameWalls:Mod")?.Invoke(null, []);
			var settings = AccessTools.DeclaredPropertyGetter("NanameWalls.NanameWalls:Settings")?.Invoke(mod, []);
			groupNanameWalls = AccessTools.DeclaredField("NanameWalls.Settings:groupNanameWalls")?.GetValue(settings) is true;
		}
	}
}