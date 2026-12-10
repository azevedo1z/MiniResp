```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.9974)
13th Gen Intel Core i5-13420H 2.10GHz, 1 CPU, 12 logical and 8 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Toolchain=InProcessEmitToolchain  

```
| Method         | Transport        | Mean      | Error     | StdDev    | Median    | Gen0   | Allocated |
|--------------- |----------------- |----------:|----------:|----------:|----------:|-------:|----------:|
| **&#39;SET then GET&#39;** | **TCP**              | **90.242 μs** | **2.7905 μs** | **8.0957 μs** | **88.962 μs** |      **-** |     **631 B** |
| **&#39;SET then GET&#39;** | **in-memory stream** |  **5.952 μs** | **0.1183 μs** | **0.3277 μs** |  **5.856 μs** | **0.1373** |     **882 B** |
