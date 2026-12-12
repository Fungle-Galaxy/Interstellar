using System;
using System.Reflection;

namespace Interstellar.Android;

internal sealed class AndroidJniRef : IDisposable
{
    private static readonly Type? ObjectType = FindType("UnityEngine.AndroidJavaObject");
    private static readonly Type? ClassType = FindType("UnityEngine.AndroidJavaClass");
    private static readonly MethodInfo? CallGeneric = FindGeneric(ObjectType, "Call", 2);
    private static readonly MethodInfo? CallStaticGeneric = FindGeneric(ClassType ?? ObjectType, "CallStatic", 2);
    private static readonly MethodInfo? CallStaticVoidMethod = FindVoid(ClassType ?? ObjectType, "CallStatic");
    private static readonly MethodInfo? CallVoidMethod = FindVoid(ObjectType, "Call");

    private readonly object _object;

    private AndroidJniRef(object obj) => _object = obj;

    public static bool Available =>
        ObjectType != null && ClassType != null && CallGeneric != null &&
        CallStaticGeneric != null && CallVoidMethod != null;

    public static AndroidJniRef? NewClass(string className)
    {
        if (ClassType == null) return null;
        try
        {
            var obj = Activator.CreateInstance(ClassType, new object[] { className });
            return obj == null ? null : new AndroidJniRef(obj);
        }
        catch { return null; }
    }

    public static AndroidJniRef? NewObject(string className, params object[] args)
    {
        if (ObjectType == null) return null;
        try
        {
            var obj = Activator.CreateInstance(ObjectType, new object[] { className, args });
            return obj == null ? null : new AndroidJniRef(obj);
        }
        catch { return null; }
    }

    public T Call<T>(string method, params object[] args)
    {
        if (CallGeneric == null) return default!;
        var generic = CallGeneric.MakeGenericMethod(typeof(T));
        return (T)generic.Invoke(_object, new object[] { method, args })!;
    }

    public T CallStatic<T>(string method, params object[] args)
    {
        if (CallStaticGeneric == null) return default!;
        var generic = CallStaticGeneric.MakeGenericMethod(typeof(T));
        return (T)generic.Invoke(_object, new object[] { method, args })!;
    }

    public void CallVoid(string method, params object[] args)
        => CallVoidMethod?.Invoke(_object, new object[] { method, args });

    public void CallStaticVoid(string method, params object[] args)
        => CallStaticVoidMethod?.Invoke(_object, new object[] { method, args });

    public void Dispose()
    {
        try { (_object as IDisposable)?.Dispose(); } catch { }
    }

    private static Type? FindType(string name)
    {
        try
        {
            var type = Type.GetType(name + ", UnityEngine.AndroidJNIModule", false);
            if (type != null) return type;
        }
        catch { }

        try
        {
            var module = Assembly.Load("UnityEngine.AndroidJNIModule");
            var type = module.GetType(name, false);
            if (type != null) return type;
        }
        catch { }

        try
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(name, false);
                if (type != null) return type;
            }
        }
        catch { }
        return null;
    }

    private static MethodInfo? FindGeneric(Type? type, string name, int parameterCount)
    {
        if (type == null) return null;
        try
        {
            foreach (var method in type.GetMethods())
            {
                if (method.Name != name || !method.IsGenericMethodDefinition) continue;
                var parameters = method.GetParameters();
                if (parameters.Length == parameterCount &&
                    parameters[0].ParameterType == typeof(string))
                    return method;
            }
        }
        catch { }
        return null;
    }

    private static MethodInfo? FindVoid(Type? type, string name)
    {
        if (type == null) return null;
        try
        {
            foreach (var method in type.GetMethods())
            {
                if (method.Name != name || method.IsGenericMethodDefinition) continue;
                var parameters = method.GetParameters();
                if (parameters.Length == 2 &&
                    parameters[0].ParameterType == typeof(string) &&
                    parameters[1].ParameterType == typeof(object[]))
                    return method;
            }
        }
        catch { }
        return null;
    }
}
