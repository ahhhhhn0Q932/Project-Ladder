using System.Reflection;

// 极简 xunit [Fact]/[Theory] 运行器（支持 InlineData）：
// 手机 proot 下 Process.MainModule 返回 libproot-loader.so 导致 VSTest 误判宿主架构中止，
// 用本脚本直接反射调用测试方法。云端与电脑端正常用 `dotnet test`。
int pass = 0, fail = 0;
foreach (var dllPath in args)
{
    var dir = Path.GetDirectoryName(Path.GetFullPath(dllPath))!;
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
    {
        var name = new AssemblyName(e.Name).Name + ".dll";
        var p = Path.Combine(dir, name);
        return File.Exists(p) ? Assembly.LoadFrom(p) : null;
    };
    var asm = Assembly.LoadFrom(dllPath);
    foreach (var type in asm.GetExportedTypes())
    {
        var facts = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttributes().Any(a => a.GetType().Name is "FactAttribute" or "TheoryAttribute"))
            .ToList();
        if (facts.Count == 0) continue;
        foreach (var method in facts)
        {
            List<object[]> dataRows = new() { Array.Empty<object>() };
            if (method.GetCustomAttributes().Any(a => a.GetType().Name == "TheoryAttribute"))
            {
                var inlineData = method.GetCustomAttributesData()
                    .Where(a => a.AttributeType.Name == "InlineDataAttribute")
                    .Select(a => ExtractRow(a)).ToList();
                if (inlineData.Count > 0) dataRows = inlineData;
            }
            foreach (var row in dataRows)
            {
                var label = $"{type.Name}.{method.Name}" + (row.Length > 0 ? $"({string.Join(",", row.Select(r => r?.ToString()))})" : "");
                try
                {
                    object instance = Activator.CreateInstance(type)!;
                    try { method.Invoke(instance, row); pass++; }
                    finally { if (instance is IDisposable d) d.Dispose(); }
                }
                catch (Exception ex)
                {
                    fail++;
                    var inner = ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
                    Console.WriteLine($"FAIL {label}: {inner.GetType().Name}: {inner.Message}");
                    Console.WriteLine("  " + inner.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
                }
            }
        }
    }
}
Console.WriteLine($"TOTAL: {pass} passed, {fail} failed");
return fail > 0 ? 1 : 0;

static object[] ExtractRow(CustomAttributeData a)
{
    if (a.ConstructorArguments.Count == 1 && a.ConstructorArguments[0].ArgumentType.IsArray)
    {
        var arr = (IEnumerable<CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value;
        return arr.Select(arg => Unwrap(arg)).ToArray();
    }
    return a.ConstructorArguments.Select(arg => Unwrap(arg)).ToArray();
}

static object Unwrap(CustomAttributeTypedArgument a)
{
    if (a.ArgumentType.IsArray && a.Value is IEnumerable<CustomAttributeTypedArgument> list)
        return list.Select(Unwrap).ToArray();
    return a.Value!;
}
