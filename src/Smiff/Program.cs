using Smiff.Cli;

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

return args[0] switch
{
    "analyze" => await AnalyzeCommand.RunAsync(args[1..]),
    "render" => await RenderCommand.RunAsync(args[1..]),
    _ => Unknown(args[0]),
};

static int Unknown(string cmd)
{
    Console.Error.WriteLine($"unknown subcommand: {cmd}");
    PrintUsage();
    return 1;
}

static void PrintUsage()
{
    Console.Error.WriteLine("usage:");
    Console.Error.WriteLine("  smiff analyze <pr-number>      run LLM analysis, write JSON file");
    Console.Error.WriteLine("  smiff render <analysis-file>   serve the analysis as a local web page");
}
