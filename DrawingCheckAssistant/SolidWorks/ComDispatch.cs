using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DrawingCheckAssistant.SolidWorks
{
    public static class ComDispatch
    {
        public static object GetProperty(object target, string name, params object[] args)
        {
            return InvokeMember(target, name, BindingFlags.GetProperty, args);
        }

        public static void SetProperty(object target, string name, object value)
        {
            InvokeMember(target, name, BindingFlags.SetProperty, new[] { value });
        }

        public static object Call(object target, string name, params object[] args)
        {
            return InvokeMember(target, name, BindingFlags.InvokeMethod, args);
        }

        public static object CallWithRef(object target, string name, object[] args, params int[] refIndexes)
        {
            if (target == null)
            {
                return null;
            }

            args = args ?? new object[0];
            var modifiers = new ParameterModifier(args.Length);
            for (var index = 0; index < args.Length; index++)
            {
                modifiers[index] = false;
            }

            if (refIndexes != null)
            {
                foreach (var index in refIndexes)
                {
                    if (index >= 0 && index < args.Length)
                    {
                        modifiers[index] = true;
                    }
                }
            }

            try
            {
                return target.GetType().InvokeMember(
                    name,
                    BindingFlags.InvokeMethod,
                    null,
                    target,
                    args,
                    new[] { modifiers },
                    CultureInfo.InvariantCulture,
                    null);
            }
            catch (TargetInvocationException ex)
            {
                throw CreateDetailedException(target, name, BindingFlags.InvokeMethod, ex.InnerException ?? ex);
            }
            catch (COMException ex)
            {
                throw CreateDetailedException(target, name, BindingFlags.InvokeMethod, ex);
            }
            catch (MissingMethodException ex)
            {
                throw CreateDetailedException(target, name, BindingFlags.InvokeMethod, ex);
            }
        }

        public static string StringProperty(object target, string name)
        {
            return Convert.ToString(GetProperty(target, name), CultureInfo.InvariantCulture);
        }

        public static string StringCall(object target, string name, params object[] args)
        {
            return Convert.ToString(Call(target, name, args), CultureInfo.InvariantCulture);
        }

        public static int IntCall(object target, string name, params object[] args)
        {
            return Convert.ToInt32(Call(target, name, args), CultureInfo.InvariantCulture);
        }

        public static double DoubleProperty(object target, string name)
        {
            return Convert.ToDouble(GetProperty(target, name), CultureInfo.InvariantCulture);
        }

        private static object InvokeMember(object target, string name, BindingFlags flags, object[] args)
        {
            if (target == null)
            {
                return null;
            }

            try
            {
                return target.GetType().InvokeMember(
                    name,
                    flags,
                    null,
                    target,
                    args ?? new object[0],
                    CultureInfo.InvariantCulture);
            }
            catch (TargetInvocationException ex)
            {
                throw CreateDetailedException(target, name, flags, ex.InnerException ?? ex);
            }
            catch (COMException ex)
            {
                throw CreateDetailedException(target, name, flags, ex);
            }
            catch (MissingMethodException ex)
            {
                throw CreateDetailedException(target, name, flags, ex);
            }
        }

        private static Exception CreateDetailedException(object target, string name, BindingFlags flags, Exception ex)
        {
            var targetName = target == null ? "<null>" : target.GetType().FullName;
            var message = string.Format(
                CultureInfo.InvariantCulture,
                "SolidWorks COM call failed.\nTarget: {0}\nMember: {1}\nFlags: {2}\nError: {3}",
                targetName,
                name,
                flags,
                ex.Message);

            var comException = ex as COMException;
            if (comException != null)
            {
                message += string.Format(CultureInfo.InvariantCulture, "\nHRESULT: 0x{0:X8}", comException.ErrorCode);
            }

            return new InvalidOperationException(message, ex);
        }
    }
}
