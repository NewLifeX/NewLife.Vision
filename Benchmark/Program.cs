using System;

var benchmarks = new VisionBenchmarks();
benchmarks.Setup();

var scale = 1.0;
foreach (var argument in args)
{
    if (argument.StartsWith("--scale=", StringComparison.Ordinal)) scale = Double.Parse(argument.Substring(8));
}

Console.WriteLine($"NewLife.Vision 性能基线（scale={scale}）");
Console.WriteLine($"环境：{Environment.OSVersion}，{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}，{Environment.Version}");
benchmarks.RunAll(scale);
