using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    // Small record that travels with each histogram. Times come from the acquisition task, the rest from Run.SetAcq
    public struct Acq {
        public double Start;     // s, PC clock (see Clock)
        public double TimeEff;   // s, effective acquisition time
        public int Pass;         // number of the loop pass, from 0
        public int[] Loop;       // Actual of LOOP1..LOOP5
        public double[] Pos;     // mean position of each stepper during the acquisition, user units
    }

    public sealed class Data
    {
        private readonly TypeData[] ringData;
        public readonly Acq[] RingAcq;   // one record per slot of the ring
        public readonly TypeData[] Archive;
        public readonly TypeData[] Temp;

        public Memory<TypeData> Slice; // current slice of data for plotting, either from the ring buffer or the archive
        public Acq Acq;                // record of the current slice

        public readonly int NumBins; // number of bins for a single detector/histogram
        public readonly int NumPages; // number of detectors/histograms per acquisition
        public readonly int NumElem; // total number of bins for a single acquisition
        public readonly int NumAcq;   // number of acquisitions in the ring buffer
        public readonly int NumSlices;   // number of slices in the archive

        public volatile int Produced; // histograms written by the acquisition task
        public volatile int Consumed; // histograms taken by the measurement

        public readonly List<Func<double>> Att = [];  // simulated attenuators (dB, positive = fewer counts): added by StepSimAtt, read by the simulated Spc
        public double Trans() => Math.Pow(10, -Att.Sum(att => att()) / 10);   // transmission of all of them now

        public Data() {
            NumBins = Set.Spc.NumBins;
            NumPages = Set.Spc.NumDet * Set.Spc.NumBoard;
            NumElem = NumBins * NumPages;
            NumAcq = Konst.MAX_ACQ;
            NumSlices = 1;

            ringData = new TypeData[NumAcq * NumElem];
            RingAcq = new Acq[NumAcq];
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
            Acq = RingAcq[n % NumAcq];
            Consumed = n + 1;
            }
        }
}
