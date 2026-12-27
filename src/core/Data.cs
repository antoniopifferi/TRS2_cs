using System;
using System.Threading;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    public sealed class Data
    {
        private readonly TypeData[] ringData;
        public readonly TypeData[] Archive;
        public readonly TypeData[] Temp;

        public Memory<TypeData> Slice; // current slice of data for plotting, either from the ring buffer or the archive

        public readonly int NumBins; // number of bins for a single detector/histogram
        public readonly int NumPages; // number of detectors/histograms per acquisition
        public readonly int NumElem; // total number of bins for a single acquisition
        public readonly int NumAcq;   // number of acquisitions in the ring buffer
        public readonly int NumSlices;   // number of slices in the archive

        public volatile int Produced; // histograms written by the acquisition task
        public volatile int Consumed; // histograms taken by the measurement

        public volatile float Att; // attenuation (dB, positive = fewer counts): set by a Step (worker thread), read by a Spc (acquisition task); 0 at every new Data

        public Data() {
            NumBins = Set.Spc.NumBins;
            NumPages = Set.Spc.NumDet * Set.Spc.NumBoard;
            NumElem = NumBins * NumPages;
            NumAcq = Konst.MAX_ACQ;
            NumSlices = 1;

            ringData = new TypeData[NumAcq * NumElem];
            Archive = new TypeData[NumSlices * NumElem];
            Temp = new TypeData[NumElem];
        }

        public Span<TypeData> Ring(int slot) => ringData.AsSpan(slot * NumElem, NumElem);

        public void CopyArchive(int slice) {
            Slice = Archive.AsMemory(slice * NumElem, NumElem);
            CopyNext(Slice);
        }

        public void CopyTemp() {
            Slice = Temp.AsMemory();
            CopyNext(Slice);
        }

        void CopyNext(Memory<TypeData> destination) {
            int n = Consumed;

            while (n >= Produced) { Run.CheckAbort(); Thread.Yield(); } // leave on Abort or SPC error

            Ring(n % NumAcq).CopyTo(destination.Span);
            Consumed = n + 1;
            }
        }
}
