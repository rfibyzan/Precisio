using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>
/// Windows calls every <c>BS_OWNERDRAW</c> button a push button that is never checked. This gives the ones drawn as
/// a radio, a checkbox or a segment the role and the checked state they show, so screen readers say them.
/// </summary>
internal static unsafe class ButtonAccessibility
{
    private const uint BM_GETSTATE = 0x00F2;
    private const nint BST_CHECKED = 0x0001;
    private const nuint SubclassId = 1;
    private const uint ChildIdSelf = 0;
    private const uint ObjIdClient = unchecked((uint)(int)OBJECT_IDENTIFIER.OBJID_CLIENT);

    /// <summary>Lives as long as the process; <c>null</c> where Windows cannot create it.</summary>
    private static IAccPropServices* s_properties;
    private static bool s_created;

    /// <summary>Gives <paramref name="button"/> its role. A push button needs nothing.</summary>
    public static void Attach(HWND button, ButtonKind kind)
    {
        uint role;
        switch (kind)
        {
            case ButtonKind.Checkbox:
                role = PInvoke.ROLE_SYSTEM_CHECKBUTTON;
                break;
            case ButtonKind.Radio or ButtonKind.Segment:
                role = PInvoke.ROLE_SYSTEM_RADIOBUTTON;
                break;
            default:
                return;
        }

        PInvoke.SetWindowSubclass(button, &Procedure, SubclassId, 0);
        if (Properties is not null and var properties)
        {
            var value = default(VARIANT);
            value.Anonymous.Anonymous.vt = VARENUM.VT_I4;
            value.Anonymous.Anonymous.Anonymous.lVal = (int)role;
            properties->SetHwndProp(button, ObjIdClient, ChildIdSelf, PInvoke.PROPID_ACC_ROLE, value);
        }
    }

    /// <summary>Reports the button as checked or not, and tells a screen reader that is listening.</summary>
    public static void SetChecked(HWND button, bool isChecked)
    {
        // The same procedure and id again only replaces the data it gets.
        PInvoke.SetWindowSubclass(button, &Procedure, SubclassId, isChecked ? 1u : 0u);
        PInvoke.NotifyWinEvent(PInvoke.EVENT_OBJECT_STATECHANGE, button, (int)OBJECT_IDENTIFIER.OBJID_CLIENT, (int)ChildIdSelf);
    }

    private static IAccPropServices* Properties
    {
        get
        {
            if (!s_created)
            {
                s_created = true;
                IAccPropServices* created;
                Guid service = IAccPropServices.IID_Guid;
                Guid implementation = typeof(CAccPropServices).GUID;
                if (PInvoke.CoCreateInstance(&implementation, null, CLSCTX.CLSCTX_INPROC_SERVER, &service, (void**)&created).Succeeded)
                {
                    s_properties = created;
                }
            }

            return s_properties;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint isChecked)
    {
        LRESULT result = PInvoke.DefSubclassProc(hwnd, message, wParam, lParam);
        if (message == BM_GETSTATE && isChecked != 0)
        {
            // Where screen readers look for the check mark; the focus and pressed bits stay Windows' own.
            return (LRESULT)(result.Value | BST_CHECKED);
        }

        if (message == PInvoke.WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(hwnd, &Procedure, id);
        }

        return result;
    }
}
