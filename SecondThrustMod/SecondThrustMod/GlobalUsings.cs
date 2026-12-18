// ilspy 反编译输出里 System 和 UnityEngine 同时 using，Object 有歧义。
// 统一按 UnityEngine.Object 解析（与反编译输出一致）。
global using Object = UnityEngine.Object;
