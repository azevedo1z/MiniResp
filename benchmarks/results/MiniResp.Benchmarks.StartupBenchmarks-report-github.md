```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10248)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Toolchain=InProcessEmitToolchain  InvocationCount=64  IterationCount=20  
UnrollFactor=1  WarmupCount=3  

```
| Method                       | Mean        | Error     | StdDev    | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated    | Alloc Ratio |
|----------------------------- |------------:|----------:|----------:|------:|--------:|----------:|----------:|----------:|-------------:|------------:|
| &#39;MiniResp, TCP&#39;              |    483.8 μs |  50.06 μs |  53.56 μs |  1.01 |    0.15 |         - |         - |         - |     13.63 KB |        1.00 |
| &#39;MiniResp, in-memory stream&#39; |    152.5 μs |   4.62 μs |   5.14 μs |  0.32 |    0.03 |         - |         - |         - |      12.7 KB |        0.93 |
| &#39;Garnet in-process, TCP&#39;     | 22,254.5 μs | 914.84 μs | 939.48 μs | 46.50 |    5.09 | 1515.6250 | 1046.8750 | 1000.0000 | 176035.52 KB |   12,916.33 |
