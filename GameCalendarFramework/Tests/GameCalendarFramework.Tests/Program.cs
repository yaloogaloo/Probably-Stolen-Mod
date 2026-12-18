using System.Reflection;
using System.Runtime.Loader;

namespace GameCalendarFramework.Tests;

internal static class Program
{
    internal static string ManagedDir { get; } = Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "GameManagedDir").Value;

    private static int Main()
    {
        AssemblyLoadContext.Default.Resolving += ResolveGameAssembly;
        var tests = new TestRunner();
        CoreTests.Run(tests);
        EventRegistryTests.Run(tests);
        ViewSessionTests.Run(tests);
        int setupFailures = 0;
        try { IntegrationTests.Run(tests); }
        catch (Exception error) { Console.Error.WriteLine($"FAIL INTEGRATION setup\n{error}"); setupFailures++; }
        CalendarItemTests.Run(tests);
        try { ScannerTests.Run(tests); }
        catch (Exception error) { Console.Error.WriteLine($"FAIL MODSCANNER setup\n{error}"); setupFailures++; }
        int failures = tests.Failed + setupFailures;
        Console.WriteLine($"TOTAL: {tests.Passed} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static Assembly ResolveGameAssembly(AssemblyLoadContext context, AssemblyName name)
    {
        string path = Path.Combine(ManagedDir, name.Name + ".dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }
}

internal sealed class TestRunner
{
    public int Passed { get; private set; }
    public int Failed { get; private set; }

    public void Run(string name, Action test)
    {
        try
        {
            test();
            Passed++;
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception error)
        {
            Failed++;
            Console.Error.WriteLine($"FAIL {name}\n{error}");
        }
    }

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    public static void True(bool condition) => Equal(true, condition);
    public static void False(bool condition) => Equal(false, condition);

    public static void Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
