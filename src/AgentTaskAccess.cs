namespace TrackVice
{
    using System;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Security.AccessControl;
    using System.Security.Principal;

    // The access list of the agent's scheduled task. Tests fake it.
    public interface ITaskAccess
    {
        // Null when there is no such task.
        string Read();
        void Write(string sddl);
    }

    // Agents installed by TrackVice 2.9 to 3.1.1 gave signed-in users the right to start the task as well as to read it.
    // A self-update does not register the task again, so the agent takes that right away when it starts.
    public static class AgentTaskAccess
    {
        // FILE_GENERIC_READ and FILE_GENERIC_EXECUTE: what FRFX in the access list stands for.
        public const int ReadAndRun = 0x120089 | 0x1200A0;

        // True for the access list those versions made: signed-in users may read and start it. Any other list was not
        // made by TrackVice, or needs no change, and is left alone.
        public static bool IsOld(string sddl)
        {
            if (string.IsNullOrEmpty(sddl)) return false;
            RawAcl acl;
            try { acl = new RawSecurityDescriptor(sddl).DiscretionaryAcl; }
            catch (ArgumentException) { return false; }
            if (acl == null) return false;
            bool users = false;
            foreach (GenericAce g in acl)
            {
                CommonAce a = g as CommonAce;
                if (a == null || a.AceQualifier != AceQualifier.AccessAllowed) return false;
                SecurityIdentifier sid = a.SecurityIdentifier;
                if (AgentGuard.TrustedOwner(sid)) continue;
                if (sid.Value != "S-1-5-11" || a.AccessMask != ReadAndRun) return false;
                users = true;
            }
            return users;
        }

        // Never stops the agent: without it the task works as it did.
        public static bool Narrow(ITaskAccess task, Action<string> log)
        {
            try
            {
                if (!IsOld(task.Read())) return false;
                task.Write(AgentFiles.TaskSddl);
                log("Signed-in users could start the scheduled task. Now they can only read it.");
                return true;
            }
            catch (Exception ex)
            {
                Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                log("Could not check the permissions of the scheduled task: " + e.Message);
                return false;
            }
        }
    }

    // Through Task Scheduler itself, which changes only the access list and leaves the running task alone.
    public sealed class WinTaskAccess : ITaskAccess
    {
        const int Dacl = 4;

        static object Call(object o, string name, params object[] args)
        {
            return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args);
        }

        static object Use(Func<object, object> work)
        {
            Type t = Type.GetTypeFromProgID("Schedule.Service", true);
            object service = Activator.CreateInstance(t), folder = null, task = null;
            try
            {
                Call(service, "Connect");
                folder = Call(service, "GetFolder", "\\");
                task = Call(folder, "GetTask", Agent.TaskName);
                return work(task);
            }
            finally
            {
                foreach (object o in new object[] { task, folder, service })
                    if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
            }
        }

        public string Read()
        {
            return Use(delegate (object task) { return Call(task, "GetSecurityDescriptor", Dacl); }) as string;
        }

        public void Write(string sddl)
        {
            Use(delegate (object task) { Call(task, "SetSecurityDescriptor", sddl, 0); return null; });
        }

        // The definition of the task as XML, or null.
        public string ReadXml()
        {
            return Use(delegate (object task) { return task.GetType().InvokeMember("Xml", BindingFlags.GetProperty, null, task, null); }) as string;
        }
    }
}
