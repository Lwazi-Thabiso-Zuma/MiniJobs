using System.Linq.Expressions;
using System.Text.Json;

namespace MiniJobs;

public sealed record JobCall(string TypeName, string MethodName, string[] Arguments)
{
    public static JobCall From<T>(Expression<Func<T, Task>> call)
    {
        if (call.Body is not MethodCallExpression methodCall || methodCall.Object != call.Parameters[0])
        {
            throw new ArgumentException(
                "A job must be a single method call on the service, like s => s.SendReminder(id).",
                nameof(call));
        }

        var arguments = methodCall.Arguments
            .Select(argument => argument.Type == typeof(CancellationToken)
                ? "null"                                                  // ← NEW: don't save the token, it's supplied at run time
                : JsonSerializer.Serialize(Evaluate(argument)))
            .ToArray();

        return new JobCall(typeof(T).AssemblyQualifiedName!, methodCall.Method.Name, arguments);
    }

    public async Task InvokeAsync(IServiceProvider services, CancellationToken cancellationToken = default)   // ← CHANGED
    {
        var type = Type.GetType(TypeName, throwOnError: true)!;

        var service = services.GetService(type)
            ?? throw new InvalidOperationException($"No {type.Name} is registered for dependency injection.");

        var method = type.GetMethod(MethodName)
            ?? throw new InvalidOperationException($"{type.Name} has no public method called {MethodName}.");

        var parameters = method.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            arguments[i] = parameters[i].ParameterType == typeof(CancellationToken)
                ? cancellationToken                                       // ← NEW: swap in the real token
                : JsonSerializer.Deserialize(Arguments[i], parameters[i].ParameterType);
        }

        var task = (Task)method.Invoke(service, arguments)!;
        await task;
    }

    private static object? Evaluate(Expression expression) =>
        Expression.Lambda(expression).Compile().DynamicInvoke();
}