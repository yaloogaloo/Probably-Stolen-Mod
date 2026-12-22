using System.Reflection;
using System.Runtime.Loader;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: scan <game-managed-dir> <mod-package-dir>");
    return 1;
}

var game = Path.GetFullPath(args[0]);
var package = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Assembly-CSharp.dll"));
const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
var loader = assembly.GetType("ModLoader");
var names = (HashSet<string>)loader.GetField("gameAssemblyNames", flags).GetValue(null);
foreach (var file in Directory.GetFiles(game, "*.dll")) names.Add(Path.GetFileNameWithoutExtension(file));
var scanner = assembly.GetType("ModScanner");
var version = scanner.GetField("VERSION", flags)?.GetValue(null) ?? scanner.GetProperty("VERSION", flags)?.GetValue(null);
Console.WriteLine("VERSION=" + (version?.ToString() ?? "absent"));
var result = scanner.GetMethod("Scan", flags).Invoke(null, new object[] { Directory.GetFiles(package, "*.dll"), Array.Empty<string>(), package, false });
var type = result.GetType();
foreach (var key in new[] { "MethodsScanned", "Error", "Pending", "HardFlags" })
    Console.WriteLine(key + "=" + type.GetField(key, flags).GetValue(result));
Console.WriteLine("Refused=" + type.GetProperty("Refused", flags).GetValue(result));
var findings = type.GetMethod("FormatFindings", flags).Invoke(result, new object[] { 40 });
Console.WriteLine(findings is string text && text.Length == 0 ? "FINDINGS=none" : findings);
return 0;
