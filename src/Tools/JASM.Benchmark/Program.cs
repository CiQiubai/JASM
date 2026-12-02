// 基准测试入口：按命令行参数选择并运行当前程序集中的基准测试。

using BenchmarkDotNet.Running;

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
