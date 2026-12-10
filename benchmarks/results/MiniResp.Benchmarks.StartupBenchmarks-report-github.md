```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.9974)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Toolchain=InProcessEmitToolchain  InvocationCount=64  IterationCount=20  
UnrollFactor=1  WarmupCount=3  

```
| Method                       | Mean        | Error       | StdDev      | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated    | Alloc Ratio |
|----------------------------- |------------:|------------:|------------:|------:|--------:|----------:|----------:|----------:|-------------:|------------:|
| &#39;MiniResp, TCP&#39;              |    718.8 μs |    97.05 μs |   107.87 μs |  1.02 |    0.23 |         - |         - |         - |     13.93 KB |        1.00 |
| &#39;MiniResp, in-memory stream&#39; |    275.8 μs |    54.89 μs |    63.21 μs |  0.39 |    0.11 |         - |         - |         - |     12.97 KB |        0.93 |
| &#39;Garnet in-process, TCP&#39;     | 29,754.1 μs | 6,178.56 μs | 7,115.24 μs | 42.39 |   12.21 | 1515.6250 | 1031.2500 | 1000.0000 | 176038.65 KB |   12,641.20 |
