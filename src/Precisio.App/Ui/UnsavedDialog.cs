using Precisio.App.Resources;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>Asks what to do with unsaved changes, with buttons that say what they do instead of Yes and No.</summary>
internal static unsafe class UnsavedDialog
{
    /// <returns><c>IDYES</c> to save, <c>IDNO</c> to let the changes go, <c>IDCANCEL</c> to go back.</returns>
    public static MESSAGEBOX_RESULT Show(HWND owner, string body)
    {
        fixed (char* window = Strings.AppTitle, title = Strings.UnsavedTitle, content = body, save = Strings.MacroSave,
            discard = Strings.UnsavedDiscard, cancel = Strings.Cancel)
        {
            TASKDIALOG_BUTTON* buttons = stackalloc TASKDIALOG_BUTTON[3];
            buttons[0] = new TASKDIALOG_BUTTON { nButtonID = (int)MESSAGEBOX_RESULT.IDYES, pszButtonText = save };
            buttons[1] = new TASKDIALOG_BUTTON { nButtonID = (int)MESSAGEBOX_RESULT.IDNO, pszButtonText = discard };
            buttons[2] = new TASKDIALOG_BUTTON { nButtonID = (int)MESSAGEBOX_RESULT.IDCANCEL, pszButtonText = cancel };
            var config = new TASKDIALOGCONFIG
            {
                cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                hwndParent = owner,
                dwFlags = TASKDIALOG_FLAGS.TDF_ALLOW_DIALOG_CANCELLATION | TASKDIALOG_FLAGS.TDF_POSITION_RELATIVE_TO_WINDOW,
                pszWindowTitle = window,
                pszMainInstruction = title,
                pszContent = content,
                cButtons = 3,
                pButtons = buttons,
                nDefaultButton = (int)MESSAGEBOX_RESULT.IDYES,
            };
            int answer;
            PInvoke.TaskDialogIndirect(&config, &answer, null, null).ThrowOnFailure();
            return (MESSAGEBOX_RESULT)answer;
        }
    }
}
