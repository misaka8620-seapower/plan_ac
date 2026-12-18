using System.IO;
using SeaPower;

namespace SubAmmunitionMod;

/// <summary>
/// 0.9.0 兼容：游戏删除了 <c>Utils.openIniFile(string fullPath, bool, bool, bool)</c>（绝对路径 4 参重载），
/// 只保留 <c>openIniFile(string rootPath, string name, bool logErrors, bool useCaching)</c>。
/// 后者内部是 <c>Path.Join(rootPath, name)</c>，对绝对目录同样成立，行为与原版一致。
/// 统一从这里打开 ini，避免再绑到已删除的重载上。
/// </summary>
internal static class SubAmmunitionIni
{
	internal static IniHandler Open(string fullPath, bool logErrors = false, bool useCaching = false)
	{
		if (string.IsNullOrEmpty(fullPath))
		{
			return null;
		}
		string dir = Path.GetDirectoryName(fullPath);
		string name = Path.GetFileName(fullPath);
		if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name))
		{
			return null;
		}
		return Utils.openIniFile(dir, name, logErrors, useCaching);
	}
}
