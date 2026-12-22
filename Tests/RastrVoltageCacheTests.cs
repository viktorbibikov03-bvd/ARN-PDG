using System;
using System.Collections.Generic;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;
using ASTRALib;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки числа чтений COM и сброса кэша без запуска сервера Барс
    /// </summary>
    [TestFixture]
    [SuppressMessage("Interoperability", "CA1416",
        Justification = "COM-интерфейсы подменены; Барс не создается.")]
    public sealed class RastrVoltageCacheTests
    {
        /// <summary>
        /// Проверяемый адаптер с подмененным источником таблиц
        /// </summary>
        private RastrAdapter _adapter = null!;

        /// <summary>
        /// Значения столбцов тестовой таблицы узлов
        /// </summary>
        private Dictionary<string, object> _values = null!;

        /// <summary>
        /// Количество чтений расчетного напряжения через COM
        /// </summary>
        private int _reads;

        /// <summary>Признак ошибки расчета УР.</summary>
        private bool _failCalculation;

        /// <summary>
        /// Подключает тестовые COM-интерфейсы
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _reads = 0;
            _failCalculation = false;
            _values = new Dictionary<string, object>
            {
                ["ny"] = 564, ["sta"] = false, ["vras"] = 510d,
                ["qmin"] = -100d, ["qmax"] = 0d, ["vzd"] = 510d
            };
            Cols columns = TableProxy.Create<Cols>((method, args) =>
            {
                string name = (string)args![0]!;

                return TableProxy.Create<ICol>((columnMethod, values) =>
                {
                    if (columnMethod.Name == "set_Z")
                    {
                        _values[name] = values![1]!;
                        return null;
                    }

                    if (name == "vras")
                    {
                        _reads++;
                    }

                    return _values[name];
                });
            });
            ITable table = TableProxy.Create<ITable>((method, args) =>
                method.Name == "get_Cols" ? columns : 1);
            Tables tables = TableProxy.Create<Tables>((method, args) =>
                (string)args![0]! == "node" ? table : null);
            IRastr rastr = TableProxy.Create<IRastr>((method, args) =>
            {
                switch (method.Name)
                {
                    case "get_Tables":
                    {
                        return tables;
                    }
                    case "rgm":
                    {
                        if (_failCalculation)
                        {
                            throw new InvalidOperationException("Сбой УР");
                        }

                        return RastrRetCode.AST_OK;
                    }
                    case "ReadPnt":
                    {
                        return RastrRetCode.AST_OK;
                    }
                    case "RgmMpt":
                    {
                        args![2] = RastrRetCode.AST_OK;
                        return null;
                    }
                    default:
                    {
                        throw new NotSupportedException(method.Name);
                    }
                }
            });

            _adapter = new RastrAdapter();
            typeof(RastrAdapter).GetField("_rastr", BindingFlags.Instance
                | BindingFlags.NonPublic)!.SetValue(_adapter, rastr);
            typeof(RastrAdapter).GetMethod("RefreshTables",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(
                _adapter, null);
        }

        /// <summary>
        /// Освобождает тестовый адаптер
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            _adapter?.Dispose();
        }

        /// <summary>
        /// Повторные проверки одного состояния не читают COM
        /// </summary>
        [Test]
        public void GetVoltage_UnchangedStateReadsColumnOnce()
        {
            for (int index = 0; index < 100; index++)
            {
                Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(510));
            }

            Assert.That(_reads, Is.EqualTo(1));
        }

        /// <summary>
        /// Изменения состояния требуют нового чтения напряжения
        /// </summary>
        /// <param name="operation">Способ изменения состояния</param>
        [TestCase("calculation")]
        [TestCase("hour")]
        [TestCase("saved")]
        [TestCase("power")]
        [TestCase("voltage")]
        [TestCase("state")]
        [TestCase("undo")]
        [TestCase("undoAll")]
        public void GetVoltage_ChangedStateReadsFreshValue(string operation)
        {
            if (operation.StartsWith("undo", StringComparison.Ordinal))
            {
                _adapter.SetNodeSetVoltage(564, 520);
            }

            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(510));
            _values["vras"] = 520d;

            switch (operation)
            {
                case "calculation":
                {
                    _adapter.CalculateRegime();
                    break;
                }
                case "hour":
                {
                    _adapter.SelectHour(2);
                    break;
                }
                case "saved":
                {
                    _adapter.ReadSavedHour(2);
                    break;
                }
                case "power":
                {
                    _adapter.SetControlledDeviceReactivePower(564, -50);
                    break;
                }
                case "voltage":
                {
                    _adapter.SetControlledDeviceVoltage(564, 520, -100, 0);
                    break;
                }
                case "state":
                {
                    _adapter.SetControlledDeviceState(564, true);
                    break;
                }
                case "undo":
                {
                    _adapter.UndoLastChange();
                    break;
                }
                case "undoAll":
                {
                    _adapter.UndoAllChanges();
                    break;
                }
            }

            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(520));
            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(520));
            Assert.That(_reads, Is.EqualTo(2));
        }

        /// <summary>
        /// Ошибка УР не оставляет в кэше прежние значения
        /// </summary>
        [Test]
        public void Calculate_ThrowsInvalidatesCachedVoltage()
        {
            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(510));
            _values["vras"] = 515d;
            _failCalculation = true;

            Assert.Throws<InvalidOperationException>(() =>
                _adapter.CalculateRegime());

            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(515));
            Assert.That(_reads, Is.EqualTo(2));
        }

        /// <summary>
        /// Отсутствующее напряжение обновляется после расчета
        /// </summary>
        [Test]
        public void GetVoltage_DisabledNodeIsRefreshedAfterCalculation()
        {
            _values["sta"] = true;
            Assert.That(_adapter.GetNodeVoltage(564), Is.Null);
            _values["sta"] = false;
            Assert.That(_adapter.GetNodeVoltage(564), Is.Null);

            _adapter.CalculateRegime();

            Assert.That(_adapter.GetNodeVoltage(564), Is.EqualTo(510));
            Assert.That(_reads, Is.EqualTo(1));
        }

        /// <summary>
        /// Перенаправляет вызовы COM на тестовые данные
        /// </summary>
        public class TableProxy : DispatchProxy
        {
            /// <summary>
            /// Обработчик вызова интерфейса
            /// </summary>
            private Func<MethodInfo, object?[]?, object?> _handler = null!;

            /// <summary>
            /// Создает подмену интерфейса
            /// </summary>
            /// <typeparam name="T">Тип COM-интерфейса</typeparam>
            /// <param name="handler">Обработчик вызовов</param>
            /// <returns>Подмена интерфейса</returns>
            public static T Create<T>(
                Func<MethodInfo, object?[]?, object?> handler) where T : class
            {
                T proxy = Create<T, TableProxy>();
                ((TableProxy)(object)proxy)._handler = handler;
                return proxy;
            }

            /// <summary>
            /// Передает вызов обработчику
            /// </summary>
            /// <param name="method">Метод интерфейса</param>
            /// <param name="args">Параметры вызова</param>
            /// <returns>Результат обработчика</returns>
            protected override object? Invoke(
                MethodInfo? method, object?[]? args)
            {
                return _handler(method!, args);
            }
        }
    }
}
