using System;
using System.Reflection;

namespace VrdoPdg.Tests.Fakes
{
    /// <summary>
    /// Управляемая подмена внешнего интерфейса для проверки отказов
    /// </summary>
    public class DelegateProxy : DispatchProxy
    {
        private Func<MethodInfo, object?[]?, object?> _handler = null!;
        public static T For<T>(Func<MethodInfo, object?[]?, object?> handler)
            where T : class
        {
            T result = Create<T, DelegateProxy>();
            ((DelegateProxy)(object)result)._handler = handler;
            return result;
        }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
            => _handler(method!, args);
    }
}
