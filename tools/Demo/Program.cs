using OpenTap;
using ProductionTester.Demo;

if (args.Length != 2 || args[0] != "generate")
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/Demo -- generate <repository-root>");
    return 2;
}
ProductionPlans.Generate(Path.GetFullPath(args[1]));
Console.WriteLine("Generated native .TapPlan files and matching bench profiles.");
return 0;
