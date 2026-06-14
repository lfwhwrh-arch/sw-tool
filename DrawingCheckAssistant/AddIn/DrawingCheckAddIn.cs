using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DrawingCheckAssistant.Checks;
using DrawingCheckAssistant.Rules;
using DrawingCheckAssistant.SolidWorks;
using DrawingCheckAssistant.Ui;
using Microsoft.Win32;

namespace DrawingCheckAssistant.AddIn
{
    [ComVisible(true)]
    [Guid("0EBD97B2-9120-4665-A447-6A3B64510E21")]
    [ProgId("DrawingCheckAssistant.AddIn")]
    public sealed class DrawingCheckAddIn : ISwAddin
    {
        private const string AddInTitle = CheckResultsForm.ApplicationTitle;
        private const int MainCommandId = 1;
        private dynamic _swApp;
        private int _addinCookie;

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            _swApp = ThisSW;
            _addinCookie = Cookie;
            _swApp.SetAddinCallbackInfo2(0, this, _addinCookie);
            AddCommands();
            EnsureDefaultRulesFile();
            return true;
        }

        public bool DisconnectFromSW()
        {
            RemoveCommands();
            _swApp = null;
            return true;
        }

        public void ShowCheckWindow()
        {
            try
            {
                var rules = RuleConfigLoader.Load(RuleConfigLoader.GetDefaultRulesPath());
                var context = new DrawingContextFactory(_swApp).CreateFromActiveDocument();
                var results = new CheckEngine(rules).Run(context);

                using (var form = new CheckResultsForm(results))
                {
                    form.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, AddInTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public int EnableCheckWindow()
        {
            return 1;
        }

        private void AddCommands()
        {
            var commandManager = _swApp.GetCommandManager(_addinCookie);
            int errors = 0;
            var group = commandManager.CreateCommandGroup2(
                1001,
                AddInTitle,
                "发布前检查图纸名称、材质、重量、技术要求、尺寸等项目",
                "",
                -1,
                true,
                ref errors);

            group.AddCommandItem2(
                "图纸检查",
                -1,
                "运行图纸发布检查",
                "图纸检查",
                0,
                "ShowCheckWindow",
                "EnableCheckWindow",
                MainCommandId,
                3);

            group.HasToolbar = true;
            group.HasMenu = true;
            group.Activate();
        }

        private void RemoveCommands()
        {
            if (_swApp == null)
            {
                return;
            }

            var commandManager = _swApp.GetCommandManager(_addinCookie);
            commandManager.RemoveCommandGroup(1001);
        }

        private static void EnsureDefaultRulesFile()
        {
            var target = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drawing-check-rules.json");
            RuleConfigLoader.SaveSampleIfMissing(target);
        }

        [ComRegisterFunction]
        public static void RegisterFunction(Type type)
        {
            RegisterSolidWorksAddIn(type);
        }

        [ComUnregisterFunction]
        public static void UnregisterFunction(Type type)
        {
            UnregisterSolidWorksAddIn(type);
        }

        private static void RegisterSolidWorksAddIn(Type type)
        {
            var guid = type.GUID.ToString("B");
            using (var addinKey = Registry.CurrentUser.CreateSubKey(@"Software\SolidWorks\AddIns\" + guid))
            {
                addinKey.SetValue(null, 1);
                addinKey.SetValue("Title", AddInTitle);
                addinKey.SetValue("Description", "SolidWorks drawing release checker.");
            }

            using (var startupKey = Registry.CurrentUser.CreateSubKey(@"Software\SolidWorks\AddInsStartup\" + guid))
            {
                startupKey.SetValue(null, 1);
            }
        }

        private static void UnregisterSolidWorksAddIn(Type type)
        {
            var guid = type.GUID.ToString("B");
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\SolidWorks\AddIns\" + guid, false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\SolidWorks\AddInsStartup\" + guid, false);
        }
    }

    [ComVisible(true)]
    [Guid("DA306A0D-EAC5-4406-8610-B1DA805D9270")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface ISwAddin
    {
        [DispId(1)]
        bool ConnectToSW(object ThisSW, int Cookie);

        [DispId(2)]
        bool DisconnectFromSW();
    }
}
