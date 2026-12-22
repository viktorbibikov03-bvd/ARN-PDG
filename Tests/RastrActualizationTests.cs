using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using ASTRALib;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Model;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// События и сбои COM заменяются управляемым транспортом
    /// </summary>
    public interface IRastrWithEvents : IRastr, _IRastrEvents_Event { }

    /// <summary>
    /// 
    /// </summary>
    [TestFixture]
    [SuppressMessage("Interoperability", "CA1416",
        Justification = "Используются управляемые подмены COM-интерфейсов.")]
    public sealed class RastrActualizationTests
    {
        /// <summary>
        /// 
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _macro = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _csv = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _mt = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _vzd = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private int _lock;

        /// <summary>
        /// 
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vrdo_macro_" +
                Guid.NewGuid().ToString("N"));
            _macro = Path.Combine(_root, "actualization.rbs");
            _csv = Path.Combine(_root, "Results", "171226", "BarsCSV",
                "smp_smzu.csv");
            _mt = Path.Combine(_root, "Results", "171226",
                "smzu_mega_act.mptsmz");
            _vzd = Path.Combine(_root, "FilesRegim", "2026_12_14",
                "smp_vzd.csv");

            Write(_csv, "original topology");
            Write(_mt, "old result");
            Write(_vzd, "voltage");
            File.SetLastWriteTimeUtc(_csv, new DateTime(2020, 1, 1));
            File.SetLastWriteTimeUtc(_mt, new DateTime(2020, 1, 1));
            Write(Path.Combine(_root, "Macro", "Date", "tDATE.txt"),
                "171226\r\n");
            Write(Path.Combine(_root, "Macro", "Date", "tDATE_smzu.txt"),
                "2026_12_14\r\n");
            Write(Path.Combine(_root, "FilesRegim", "2026_12_14",
                "smzu_mega.mptsmz"));
            Write(Path.Combine(_root, "Source", "Vetvi_BMT_SMZU.bsmap"));
            Write(Path.Combine(_root, "SHABLON", "bsmap.bsmap"));
            Write(Path.Combine(_root, "SHABLON", "мегаточка_смзу.mptsmz"));

            foreach (string file in new[] { "pgen.csv", "genlm.csv",
                "pload.csv", "Смена параметров.csv" })
            {
                Write(Path.Combine(Path.GetDirectoryName(_csv)!, file));
            }
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            File.WriteAllText(_macro, "PATH_ROOT = \"" +
                Path.TrimEndingDirectorySeparator(_root) + "\"\r\n",
                Encoding.GetEncoding(1251));
            _lock = 7;
        }

        /// <summary>
        /// 
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Adapter_RunUsesMacroFromApplicationDirectory()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Macro",
                "Актуализация МТ ВРДО.rbs");

            byte[]? original = File.Exists(path)
                ? File.ReadAllBytes(path)
                : null;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(_macro, path, true);

            try
            {
                Assert.That(ActualizationMacroFiles.Read().MegapointPath,
                    Is.EqualTo(_mt));
                var rastr = DelegateProxy.For<IRastr>((method, args) =>
                {
                    if (method.Name == "get_LockEvent")
                    {
                        return _lock;
                    }

                    if (method.Name == "set_LockEvent")
                    {
                        _lock = (int)args![0]!;
                        return null;
                    }

                    Assert.That(method.Name, Is.EqualTo("ExecMacroPath"));
                    Assert.That(args![0], Is.EqualTo(path));
                    Write(_mt, "new result");

                    return null;
                });
                using var adapter = new RastrAdapter();
                typeof(RastrAdapter).GetField("_rastr", BindingFlags.Instance
                    | BindingFlags.NonPublic)!.SetValue(adapter, rastr);

                Assert.That(adapter.RunActualizationMacro(_csv, _vzd,
                    _ => Write(_csv, "new topology")), Is.EqualTo(_mt));
            }
            finally
            {
                if (original == null)
                {
                    File.Delete(path);
                }
                else
                {
                    File.WriteAllBytes(path, original);
                }
            }
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Macro_NewSavedResultIsReturnedAndLockRestored()
        {
            var rastr = Rastr(() =>
            {
                Write(_mt, "new result");
                _lock = 99;
            });

            string result = Run(rastr, _ => Write(_csv, "new topology"));
            Assert.That(result, Is.EqualTo(_mt));
            Assert.That(File.ReadAllText(_csv), Is.EqualTo("new topology"));
            Assert.That(_lock, Is.EqualTo(7));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="mode"></param>
        /// <exception cref="IOException"></exception>
        /// <exception cref="OperationCanceledException"></exception>
        /// <exception cref="VrdoException"></exception>
        [TestCase("unchanged")]
        [TestCase("missing")]
        [TestCase("empty")]
        [TestCase("throw")]
        [TestCase("cancel")]
        [TestCase("domain")]
        [TestCase("writer")]
        public void Macro_FailureRestoresTopologyBytesAndTimestamp(string mode)
        {
            byte[] original = File.ReadAllBytes(_csv);
            DateTime stamp = File.GetLastWriteTimeUtc(_csv);

            var rastr = Rastr(() =>
            {
                if (mode == "missing")
                {
                    File.Delete(_mt);
                }

                if (mode == "empty")
                {
                    Write(_mt, "");
                }

                if (mode == "throw")
                {
                    throw new IOException("macro failed");
                }

                if (mode == "cancel")
                {
                    throw new OperationCanceledException();
                }

                if (mode == "domain")
                {
                    throw new VrdoException("test", "cause");
                }
            });

            Exception error = Assert.Catch<Exception>(() => Run(rastr, _ =>
            {
                Write(_csv, "changed");

                if (mode == "writer")
                {
                    throw new IOException("writer failed");
                }
            }))!;

            Assert.That(error, mode == "cancel"
                ? Is.TypeOf<OperationCanceledException>()
                : Is.TypeOf<VrdoException>());

            Assert.That(File.ReadAllBytes(_csv), Is.EqualTo(original));
            Assert.That(File.GetLastWriteTimeUtc(_csv), Is.EqualTo(stamp));
            Assert.That(_lock, Is.EqualTo(7));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <exception cref="IOException"></exception>
        [Test]
        public void Macro_RestoreFailureKeepsBothCauses()
        {
            var rastr = Rastr(() => throw new IOException("macro failure"));
            var error = Assert.Throws<VrdoException>(() => Run(rastr, _ =>
            {
                File.Delete(_csv);
                Directory.CreateDirectory(_csv);
            }))!;

            Assert.That(error.Details, Does.Contain("macro failure")
                .And.Contain("Не удалось восстановить исходный CSV"));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Macro_NullWriterFailsBeforeComCall()
        {
            Assert.Throws<ArgumentNullException>(() => Run(Rastr(() =>
                Assert.Fail("COM вызван до проверки")), null!));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <exception cref="AssertionException"></exception>
        [Test]
        public void Diagnostics_NoEventInterfacePreservesOriginalDetails()
        {
            using var diagnostics = Diagnostics(DelegateProxy.For<IRastr>(
                (_, _) => throw new AssertionException("Неожиданный вызов")));

            Assert.That(Failure(diagnostics, "cause").Details,
                Is.EqualTo("cause"));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="count"></param>
        [TestCase(0)]
        [TestCase(100)]
        public void Diagnostics_StoresLastMessagesAndRestoresLogEnable(int count)
        {
            var callbacks = new Dictionary<string, Delegate>();
            int enable = 4;
            var rastr = Events(callbacks, () => enable, value => enable = value);
            using var diagnostics = Diagnostics(rastr);
            Assert.That(enable, Is.EqualTo(1));

            if (count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    callbacks["prot"].DynamicInvoke("message-" + i);
                }

                Delegate log = callbacks["OnLog"];
                object?[] values = log.Method.GetParameters().Select(
                    parameter => parameter.ParameterType == typeof(string)
                        ? (object)"event"
                        : Activator.CreateInstance(parameter.ParameterType))
                            .ToArray();

                log.DynamicInvoke(values);
                string details = Failure(diagnostics, "cause").Details;
                Assert.That(details, Does.Contain("message-99")
                    .And.Not.Contain("message-0"));
                Assert.That(details, Does.Contain("event"));
            }
            diagnostics.Dispose();
            Assert.That(enable, Is.EqualTo(4));
            Assert.That(callbacks, Is.Empty);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="operation"></param>
        [TestCase("add_OnLog")]
        [TestCase("add_prot")]
        [TestCase("get_LogEnable")]
        [TestCase("set_LogEnable")]
        public void Diagnostics_PartialSubscriptionFailureDoesNotHideCause(
            string operation)
        {
            var callbacks = new Dictionary<string, Delegate>();
            using var diagnostics = Diagnostics(Events(callbacks, () => 4,
                _ => { }, operation));
            Assert.That(Failure(diagnostics, "cause").Details,
                Does.Contain("cause").And.Contain("subscription failure"));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="operation"></param>
        [TestCase("remove_OnLog")]
        [TestCase("remove_prot")]
        [TestCase("set_LogEnable")]
        public void Diagnostics_CleanupFailureDoesNotThrow(string operation)
        {
            bool cleanup = false;
            var callbacks = new Dictionary<string, Delegate>();
            var rastr = Events(callbacks, () => 4, _ => { }, null,
                method => cleanup && method == operation);
            using var diagnostics = Diagnostics(rastr);
            cleanup = true;

            Assert.DoesNotThrow(diagnostics.Dispose);
            Assert.That(Failure(diagnostics, "original").Details,
                Is.EqualTo("original"));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="mode"></param>
        [TestCase("missing-root")]
        [TestCase("relative-root")]
        [TestCase("empty-date")]
        [TestCase("unsafe-date")]
        public void Paths_RejectsInvalidRootAndDateBeforeCom(string mode)
        {
            if (mode == "missing-root")
            {
                File.WriteAllText(_macro, "no root");
            }

            if (mode == "relative-root")
            {
                File.WriteAllText(_macro, "PATH_ROOT = \"relative\"");
            }

            if (mode == "empty-date" || mode == "unsafe-date")
            {
                Write(Path.Combine(_root, "Macro", "Date", "tDATE_smzu.txt"),
                    mode == "empty-date"
                        ? ""
                        : "../outside");
            }
            Assert.Throws<VrdoException>(() =>
                ActualizationMacroFiles.Read(_macro));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="execute"></param>
        /// <returns></returns>
        /// <exception cref="NotSupportedException"></exception>
        private IRastr Rastr(Action execute) => DelegateProxy.For<IRastr>(
            (method, args) =>
            {
                switch (method.Name)
                {
                    case "get_LockEvent":
                    {
                        return _lock;
                    }
                    case "set_LockEvent":
                    {
                        _lock = (int)args![0]!;
                        return null;
                    }
                    case "ExecMacroPath":
                    {
                        Assert.That(args![0], Is.EqualTo(_macro));
                        execute();
                        return null;
                    }
                    default:
                    {
                        throw new NotSupportedException(method.Name);
                    }
                }
            });

        /// <summary>
        /// 
        /// </summary>
        /// <param name="callbacks"></param>
        /// <param name="read"></param>
        /// <param name="write"></param>
        /// <param name="failing"></param>
        /// <param name="shouldFail"></param>
        /// <returns></returns>
        /// <exception cref="IOException"></exception>
        /// <exception cref="NotSupportedException"></exception>
        private static IRastrWithEvents Events(
            Dictionary<string, Delegate> callbacks, Func<int> read,
            Action<int> write, string? failing = null,
            Func<string, bool>? shouldFail = null)
        {
            return DelegateProxy.For<IRastrWithEvents>((method, args) =>
            {
                if (method.Name == failing || shouldFail?.Invoke(method.Name)
                    == true)
                {
                    throw new IOException("subscription failure");
                }

                if (method.Name.StartsWith("add_", StringComparison.Ordinal))
                {
                    callbacks[method.Name.Substring(4)] = (Delegate)args![0]!;
                }
                else if (method.Name.StartsWith(
                    "remove_", StringComparison.Ordinal))
                {
                    callbacks.Remove(method.Name.Substring(7));
                }
                else if (method.Name == "get_LogEnable")
                {
                    return read();
                }
                else if (method.Name == "set_LogEnable")
                {
                    write((int)args![0]!);
                }
                else
                {
                    throw new NotSupportedException(method.Name);
                }

                return null;
            });
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="rastr"></param>
        /// <param name="write"></param>
        /// <returns></returns>
        private string Run(IRastr rastr, Action<string> write) =>
            (string)Invoke(BarsType("RastrFinalActualization").GetMethod(
                "RunFile", BindingFlags.Static | BindingFlags.NonPublic)!,
                null, rastr, _macro, _csv, _vzd, write)!;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="rastr"></param>
        /// <returns></returns>
        private static IDisposable Diagnostics(IRastr rastr) =>
            (IDisposable)BarsType("RastrActualizationDiagnostics")
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Single().Invoke(new object[] { rastr });

        /// <summary>
        /// 
        /// </summary>
        /// <param name="diagnostics"></param>
        /// <param name="details"></param>
        /// <returns></returns>
        private static VrdoException Failure(IDisposable diagnostics,
            string details) => (VrdoException)Invoke(diagnostics.GetType()
                .GetMethod("Failure", BindingFlags.Instance |
                    BindingFlags.NonPublic)!, diagnostics, details)!;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        private static Type BarsType(string name) => typeof(RastrAdapter)
            .Assembly.GetType("VrdoPdg.Infrastructure.Bars." + name, true)!;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="method"></param>
        /// <param name="target"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        private static object? Invoke(MethodInfo method, object? target,
            params object?[] args)
        {
            try
            {
                return method.Invoke(target, args);
            }
            catch (TargetInvocationException error)
            {
                ExceptionDispatchInfo.Capture(error.InnerException!).Throw();
                throw;
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="path"></param>
        /// <param name="value"></param>
        private static void Write(string path, string value = "fixture")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, value);
        }
    }
}
