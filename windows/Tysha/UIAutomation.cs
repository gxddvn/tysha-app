using System;
using System.Runtime.InteropServices;

// The few COM interfaces of UI Automation that Tysha uses to read and press the buttons of Discord, declared here because
// the program takes nothing from outside Windows and .NET Framework (ADR-006). COM finds a method by its place in the vtable,
// not by its name, so each interface lists its methods in order up to the last one Tysha calls. A method Tysha never calls
// keeps its place under the name Slot<number>_<its name>, without parameters: it must never be called. Above all, element
// slot 1 is SetFocus, and Tysha never sets the focus anywhere.
// Sources: UIAutomationClient.h of the Windows SDK, Wine's uiautomationclient.idl and their pages on learn.microsoft.com.
namespace Tysha
{
    public enum TreeScope
    {
        Element = 0x1,
        Children = 0x2,
        Descendants = 0x4,
        Subtree = 0x7,
    }

    public static class Uia
    {
        public const int ProcessIdProperty = 30002;
        public const int ControlTypeProperty = 30003;
        public const int NameProperty = 30005;
        public const int ClassNameProperty = 30012;
        public const int NativeWindowHandleProperty = 30020;
        public const int FrameworkIdProperty = 30024;
        public const int ToggleStateProperty = 30086;
        public const int AriaRoleProperty = 30101;

        public const int TogglePattern = 10015;
        public const int ScrollItemPattern = 10017;

        public const int ButtonControlType = 50000;

        public const int ToggleOff = 0;
        public const int ToggleOn = 1;
        public const int ToggleIndeterminate = 2;

        public const int AutomationElementModeFull = 1;

        public const int Ok = 0;
        public const int ElementNotAvailable = unchecked((int)0x80040201);
        public const int NotSupported = unchecked((int)0x80040204);
        public const int Timeout = unchecked((int)0x80131505);

        public static readonly Guid TogglePatternInterface = new Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70");
        public static readonly Guid ScrollItemPatternInterface = new Guid("b488300f-d015-4f19-9c29-bb595e3645ef");
    }

    /// <summary>CUIAutomation8: Windows 8 and later. Its default interface is IUIAutomation2, which can switch off the
    /// focus that pattern methods set by default, and limit how long Discord may keep Tysha waiting.</summary>
    [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")]
    public class AutomationObject
    {
    }

    /// <summary>IUIAutomation (55 methods) followed by what IUIAutomation2 adds.</summary>
    [ComImport, Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomation2
    {
        void Slot01_CompareElements();
        void Slot02_CompareRuntimeIds();
        void Slot03_GetRootElement();
        [PreserveSig] int ElementFromHandle(IntPtr window, out IUIAutomationElement element);
        void Slot05_ElementFromPoint();
        void Slot06_GetFocusedElement();
        void Slot07_GetRootElementBuildCache();
        [PreserveSig] int ElementFromHandleBuildCache(IntPtr window, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
        void Slot09_ElementFromPointBuildCache();
        void Slot10_GetFocusedElementBuildCache();
        void Slot11_CreateTreeWalker();
        void Slot12_GetControlViewWalker();
        void Slot13_GetContentViewWalker();
        void Slot14_GetRawViewWalker();
        [PreserveSig] int GetRawViewCondition(out IUIAutomationCondition condition);
        void Slot16_GetControlViewCondition();
        void Slot17_GetContentViewCondition();
        [PreserveSig] int CreateCacheRequest(out IUIAutomationCacheRequest cacheRequest);
        [PreserveSig] int CreateTrueCondition(out IUIAutomationCondition condition);
        void Slot20_CreateFalseCondition();
        void Slot21_CreatePropertyCondition();
        void Slot22_CreatePropertyConditionEx();
        void Slot23_CreateAndCondition();
        void Slot24_CreateAndConditionFromArray();
        void Slot25_CreateAndConditionFromNativeArray();
        void Slot26_CreateOrCondition();
        void Slot27_CreateOrConditionFromArray();
        void Slot28_CreateOrConditionFromNativeArray();
        void Slot29_CreateNotCondition();
        void Slot30_AddAutomationEventHandler();
        void Slot31_RemoveAutomationEventHandler();
        void Slot32_AddPropertyChangedEventHandlerNativeArray();
        void Slot33_AddPropertyChangedEventHandler();
        void Slot34_RemovePropertyChangedEventHandler();
        void Slot35_AddStructureChangedEventHandler();
        void Slot36_RemoveStructureChangedEventHandler();
        void Slot37_AddFocusChangedEventHandler();
        void Slot38_RemoveFocusChangedEventHandler();
        void Slot39_RemoveAllEventHandlers();
        void Slot40_IntNativeArrayToSafeArray();
        void Slot41_IntSafeArrayToNativeArray();
        void Slot42_RectToVariant();
        void Slot43_VariantToRect();
        void Slot44_SafeArrayToRectNativeArray();
        void Slot45_CreateProxyFactoryEntry();
        void Slot46_GetProxyFactoryMapping();
        void Slot47_GetPropertyProgrammaticName();
        void Slot48_GetPatternProgrammaticName();
        void Slot49_PollForPotentialSupportedPatterns();
        void Slot50_PollForPotentialSupportedProperties();
        void Slot51_CheckNotSupported();
        void Slot52_GetReservedNotSupportedValue();
        void Slot53_GetReservedMixedAttributeValue();
        void Slot54_ElementFromIAccessible();
        void Slot55_ElementFromIAccessibleBuildCache();
        // IUIAutomation2
        [PreserveSig] int GetAutoSetFocus([MarshalAs(UnmanagedType.Bool)] out bool autoSetFocus);
        [PreserveSig] int SetAutoSetFocus([MarshalAs(UnmanagedType.Bool)] bool autoSetFocus);
        [PreserveSig] int GetConnectionTimeout(out uint milliseconds);
        [PreserveSig] int SetConnectionTimeout(uint milliseconds);
        [PreserveSig] int GetTransactionTimeout(out uint milliseconds);
        [PreserveSig] int SetTransactionTimeout(uint milliseconds);
    }

    /// <summary>The first 12 methods of IUIAutomationElement; Tysha reads properties by their number instead of the 60 that
    /// follow.</summary>
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationElement
    {
        /// <summary>SetFocus: never called. Moving the focus into Discord is what Tysha must never do.</summary>
        void Slot01_SetFocus_NeverCalled();
        void Slot02_GetRuntimeId();
        void Slot03_FindFirst();
        void Slot04_FindAll();
        void Slot05_FindFirstBuildCache();
        [PreserveSig] int FindAllBuildCache(TreeScope scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cacheRequest,
            out IUIAutomationElementArray? found);
        [PreserveSig] int BuildUpdatedCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement updated);
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? value);
        void Slot09_GetCurrentPropertyValueEx();
        [PreserveSig] int GetCachedPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? value);
        void Slot11_GetCachedPropertyValueEx();
        [PreserveSig] int GetCurrentPatternAs(int patternId, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? pattern);
    }

    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationElementArray
    {
        [PreserveSig] int GetLength(out int length);
        [PreserveSig] int GetElement(int index, out IUIAutomationElement element);
    }

    [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationCacheRequest
    {
        [PreserveSig] int AddProperty(int propertyId);
        void Slot02_AddPattern();
        void Slot03_Clone();
        void Slot04_GetTreeScope();
        [PreserveSig] int SetTreeScope(TreeScope scope);
        void Slot06_GetTreeFilter();
        [PreserveSig] int SetTreeFilter(IUIAutomationCondition filter);
        void Slot08_GetAutomationElementMode();
        [PreserveSig] int SetAutomationElementMode(int mode);
    }

    /// <summary>A condition has no methods of its own: it is only passed back to UI Automation.</summary>
    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationCondition
    {
    }

    [ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationTogglePattern
    {
        [PreserveSig] int Toggle();
        [PreserveSig] int GetCurrentToggleState(out int state);
    }

    [ComImport, Guid("b488300f-d015-4f19-9c29-bb595e3645ef"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationScrollItemPattern
    {
        [PreserveSig] int ScrollIntoView();
    }
}
