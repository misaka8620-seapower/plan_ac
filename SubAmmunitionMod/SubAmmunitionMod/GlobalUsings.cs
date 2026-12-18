// 反编译还原出来的源码里到处是 (Object)(object)x 这种 ILSpy 惯用写法，
// 而这些文件同时 using 了 System 和 UnityEngine，编译器分不清 Object 指哪个。
// 统一按 UnityEngine.Object 解析（与 Reactor/ILSpy 反编译输出一致）。
global using Object = UnityEngine.Object;
