using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;

namespace VrdoPdg.Model.Protocol
{
    /// <summary>
    /// Протокол расчета: хранит группы однотипных сообщений и иерархию
    /// </summary>
    public sealed class CalculationProtocol
    {
        /// <summary>
        /// Объект синхронизации доступа к записям
        /// </summary>
        private readonly Lock _syncRoot = new();

        /// <summary>
        /// Записи в хронологическом порядке
        /// </summary>
        private readonly List<ProtocolEntry> _entries =
            [];

        /// <summary>
        /// Количество записей по меткам
        /// </summary>
        private readonly Dictionary<ProtocolTag, int> _counts =
            [];

        /// <summary>
        /// Последний выданный номер записи. При очистке не сбрасывается
        /// </summary>
        private int _lastEntryId;

        /// <summary>
        /// Номер, до которого записи были удалены включительно
        /// </summary>
        private int _clearedThroughId;

        /// <summary>
        /// Возникает при добавлении записи в протокол. Обработчик вызывается
        /// в потоке, добавившем запись
        /// </summary>
        [SuppressMessage("Design", "CA1003",
            Justification = "Событие передает существующую запись " +
                "протокола; тип аргумента сохраняет контракт " +
                "подписчиков.")]
        public event EventHandler<ProtocolEntry>? EntryAdded;

        /// <summary>
        /// Общее количество записей
        /// </summary>
        [SuppressMessage("Naming", "CA1721",
            Justification = "Count возвращает общее число записей, " +
                "GetCount(tag) — число записей указанного " +
                "типа.")]
        public int Count
        {
            get
            {
                lock (_syncRoot)
                {
                    return _entries.Count;
                }
            }
        }

        /// <summary>
        /// Добавляет запись в протокол
        /// </summary>
        /// <param name="tag">Метка типа записи</param>
        /// <param name="message">Текст сообщения</param>
        /// <param name="details">Пояснение к сообщению</param>
        /// <param name="parent">Родительская запись</param>
        /// <returns>Добавленная запись</returns>
        public ProtocolEntry Add(ProtocolTag tag, string message,
            string? details = null, ProtocolEntry? parent = null)
        {
            ProtocolEntry entry;
            lock (_syncRoot)
            {
                entry = CreateEntry(tag, message, details, parent);
            }

            EntryAdded?.Invoke(this, entry);
            return entry;
        }

        /// <summary>
        /// Добавляет сообщение в группу однотипных записей. Заголовок
        /// создается при первом сообщении и заново после очистки протокола
        /// </summary>
        /// <param name="group">Группа текущей операции</param>
        /// <param name="tag">Метка заголовка и вложенного сообщения</param>
        /// <param name="groupMessage">Общий заголовок
        /// однотипных сообщений</param>
        /// <param name="message">Наименование объекта или
        /// текст вложенного сообщения</param>
        /// <param name="details">Подробности по объекту,
        /// включая часы и источник данных</param>
        /// <param name="parent">Родитель группы, например
        /// запись о загрузке исходных данных</param>
        /// <returns>Добавленное вложенное сообщение</returns>
        public ProtocolEntry AddGrouped(ref ProtocolEntry? group,
            ProtocolTag tag, string groupMessage, string message,
            string? details = null, ProtocolEntry? parent = null)
        {
            ProtocolEntry? addedGroup = null;
            ProtocolEntry entry;
            lock (_syncRoot)
            {
                if (group == null || group.Id <= _clearedThroughId)
                {
                    group = CreateEntry(tag, groupMessage, null, parent);
                    addedGroup = group;
                }

                entry = CreateEntry(tag, message, details, group);
            }

            if (addedGroup != null)
            {
                EntryAdded?.Invoke(this, addedGroup);
            }

            EntryAdded?.Invoke(this, entry);
            return entry;
        }

        /// <summary>
        /// Создает запись и обновляет счетчики под блокировкой _syncRoot
        /// </summary>
        /// <param name="tag">Метка записи</param>
        /// <param name="message">Текст сообщения</param>
        /// <param name="details">Пояснение к сообщению</param>
        /// <param name="parent">Родительская запись</param>
        /// <returns>Зарегистрированная запись без отправки события</returns>
        private ProtocolEntry CreateEntry(ProtocolTag tag, string message,
            string? details, ProtocolEntry? parent)
        {
            if (parent != null && parent.Id <= _clearedThroughId)
            {
                parent = null;
            }

            ProtocolEntry entry = new(++_lastEntryId,
                DateTime.Now, tag, message ?? string.Empty,
                details ?? string.Empty, parent);
            _entries.Add(entry);
            _counts.TryGetValue(tag, out int count);
            _counts[tag] = count + 1;
            return entry;
        }

        /// <summary>
        /// Возвращает все записи в хронологическом порядке
        /// </summary>
        /// <returns>Копия списка записей</returns>
        public IReadOnlyList<ProtocolEntry> GetEntries()
        {
            lock (_syncRoot)
            {
                return _entries.GetRange(0, _entries.Count);
            }
        }

        /// <summary>
        /// Возвращает количество записей с заданной меткой
        /// </summary>
        /// <param name="tag">Метка типа записи</param>
        /// <returns>Количество записей</returns>
        public int GetCount(ProtocolTag tag)
        {
            lock (_syncRoot)
            {
                return _counts.TryGetValue(tag, out int count)
                    ? count
                    : 0;
            }
        }

        /// <summary>
        /// Удаляет записи протокола и сбрасывает счетчики меток
        /// </summary>
        /// <returns>Последний удаленный номер записи</returns>
        public int Clear()
        {
            lock (_syncRoot)
            {
                _entries.Clear();
                _counts.Clear();
                _clearedThroughId = _lastEntryId;

                return _clearedThroughId;
            }
        }
    }
}
