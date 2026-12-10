```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10248)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Toolchain=InProcessEmitToolchain  

```
| Method         | Transport        | Mean      | Error     | StdDev    | Median    | Gen0   | Allocated |
|--------------- |----------------- |----------:|----------:|----------:|----------:|-------:|----------:|
| **&#39;SET then GET&#39;** | **TCP**              | **69.354 μs** | **1.4597 μs** | **3.9958 μs** | **69.142 μs** |      **-** |     **646 B** |
| **&#39;SET then GET&#39;** | **in-memory stream** |  **6.039 μs** | **0.1176 μs** | **0.3158 μs** |  **5.927 μs** | **0.1450** |     **903 B** |
