using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Text;
using System.Text.Json;

namespace MiniJobs
{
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
                .Select(argument => JsonSerializer.Serialize(Evaluate(argument)))
                .ToArray();
            return new JobCall(typeof(T).AssemblyQualifiedName!, methodCall.Method.Name, arguments);
        }

        private static object? Evaluate(Expression expression) =>
      Expression.Lambda(expression).Compile().DynamicInvoke();


        public  async Task InvokeAsync(IServiceProvider services)
        {
            //1. Find the class by its name
            var type = Type.GetType(TypeName, throwOnError: true)!;

            //2. Ask dependency injection for an instance of it 
            var service = services.GetService(type)
    ?? throw new InvalidOperationException($"No {type.Name} is registered for dependency injection.");

            // 3. Find the method by its name
            var method = type.GetMethod(MethodName)
                ?? throw new InvalidOperationException($"{type.Name} has no public method called {MethodName}.");

            // 4. Turn each JSON argument back into a value of the right type
            var parameters = method.GetParameters();
            var arguments = new object?[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                arguments[i] = JsonSerializer.Deserialize(Arguments[i], parameters[i].ParameterType);
            }

            // 5. Call it, and wait for the Task it returns
            var task = (Task)method.Invoke(service, arguments)!;
            await task;
        }
    }
}
