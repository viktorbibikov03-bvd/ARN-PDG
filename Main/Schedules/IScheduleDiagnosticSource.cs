namespace VrdoPdg.Model.Schedules
{
    /// <summary>
    /// Предварительное получение ответа API без сопоставления графиков КП.
    /// </summary>
    public interface IScheduleDiagnosticSource
    {
        /// <summary>
        /// Включен предварительный режим без расчета ВРДО.
        /// </summary>
        bool DiagnosticsOnly { get; }

        /// <summary>
        /// Выполняет Lua-запрос и сохраняет полный ответ в читаемый лог.
        /// Дата ПДГ, календарь и соответствия UID для этого не требуются.
        /// </summary>
        void CollectDiagnostics();
    }
}
