using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Auto_LDPlayer
{
    public class LDevice
    {
        public int index;
        public string? name;
        public IntPtr topHandle;
        public IntPtr bindHandle;
        public int androidState;
        public int dnplayerPID;
        public int vboxPID;

        public int Index
        {
            get => index;
            set => index = value;
        }

        public string? Name
        {
            get => name;
            set => name = value;
        }

        public IntPtr TopHandle
        {
            get => topHandle;
            set => topHandle = value;
        }

        public IntPtr BindHandle
        {
            get => bindHandle;
            set => bindHandle = value;
        }

        public int AndroidState
        {
            get => androidState;
            set => androidState = value;
        }

        public int DnplayerPid
        {
            get => dnplayerPID;
            set => dnplayerPID = value;
        }

        public int VboxPid
        {
            get => vboxPID;
            set => vboxPID = value;
        }
    }
    // Root myDeserializedClass = JsonConvert.DeserializeObject<Root>(myJsonResponse);
    public class Operation
    {
        public int Timing { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public List<Pointtap>? Points { get; set; }
    }

    public class Pointtap
    {
        public int Id { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int State { get; set; }
    }

    public class RecordInfo
    {
        public int loopType { get; set; }
        public int loopTimes { get; set; }
        public int circleDuration { get; set; }
        public int loopInterval { get; set; }
        public int loopDuration { get; set; }
        public int accelerateTimes { get; set; }
        public int accelerateTimesEx { get; set; }
        public string recordName { get; set; } = string.Empty;
        public string createTime { get; set; } = string.Empty;
        public bool playOnBoot { get; set; }
        public int rebootTiming { get; set; }
    }

    public class Root
    {
        public List<Operation> operations { get; set; } = new();
        public RecordInfo recordInfo { get; set; } = new();
    }
}
