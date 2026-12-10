using System;
using System.Collections.Generic;
using System.Linq;

namespace KengaCAD
{
    /// <summary>
    /// Параметры Денавита — Хартенберга для одного звена: a (мм), d (мм), alpha (рад), theta_offset (рад).
    /// </summary>
    public readonly struct DhParams
    {
        public double A { get; }
        public double D { get; }
        public double Alpha { get; }
        public double ThetaOffset { get; }

        public DhParams(double a, double d, double alpha, double thetaOffset)
        {
            A = a;
            D = d;
            Alpha = alpha;
            ThetaOffset = thetaOffset;
        }
    }

    /// <summary>
    /// Результат прямой кинематики: позиция TCP, RPY, матрица 4x4, позиции звеньев.
    /// </summary>
    public class FkResult
    {
        public (double X, double Y, double Z) TcpPos { get; set; }
        public (double Rx, double Ry, double Rz) TcpRpyDeg { get; set; }
        public double[,] T { get; set; } = new double[4, 4];
        public List<(double X, double Y, double Z)> LinkPositions { get; set; } = new();
    }

    /// <summary>
    /// Кинематика 6DOF-манипулятора: FK по Денавиту — Хартенбергу.
    /// </summary>
    public static class RobotKinematics
    {
        public const int NumJoints = 6;

        /// <summary>Стандартные DH-параметры демо-робота (a, d, alpha, theta_offset).</summary>
        public static readonly DhParams[] DefaultDh = new[]
        {
            new DhParams(75, 330, Math.PI / 2, 0),
            new DhParams(300, 0, 0, 0),
            new DhParams(75, 0, Math.PI / 2, 0),
            new DhParams(0, 320, -Math.PI / 2, 0),
            new DhParams(0, 0, Math.PI / 2, 0),
            new DhParams(0, 80, 0, 0),
        };

        public static readonly DhParams[] KukaKR6 = new[]
        {
            new DhParams(25, 400, Math.PI / 2, 0),
            new DhParams(315, 0, 0, 0),
            new DhParams(35, 0, Math.PI / 2, 0),
            new DhParams(0, 365, -Math.PI / 2, 0),
            new DhParams(0, 0, Math.PI / 2, 0),
            new DhParams(0, 80, 0, 0),
        };

        public static readonly DhParams[] AbbIRB120 = new[]
        {
            new DhParams(0, 290, Math.PI / 2, 0),
            new DhParams(270, 0, 0, 0),
            new DhParams(70, 0, Math.PI / 2, 0),
            new DhParams(0, 302, -Math.PI / 2, 0),
            new DhParams(0, 0, Math.PI / 2, 0),
            new DhParams(0, 72, 0, 0),
        };

        public static readonly DhParams[] FanucLRMate = new[]
        {
            new DhParams(50, 330, Math.PI / 2, 0),
            new DhParams(330, 0, 0, 0),
            new DhParams(35, 0, Math.PI / 2, 0),
            new DhParams(0, 335, -Math.PI / 2, 0),
            new DhParams(0, 0, Math.PI / 2, 0),
            new DhParams(0, 80, 0, 0),
        };

        public static readonly DhParams[] UR5 = new[]
        {
            new DhParams(0, 89.2, Math.PI / 2, 0),
            new DhParams(-425, 0, 0, 0),
            new DhParams(-392.2, 0, 0, 0),
            new DhParams(0, 109.3, Math.PI / 2, 0),
            new DhParams(0, 94.75, -Math.PI / 2, 0),
            new DhParams(0, 82.5, 0, 0),
        };

        public static readonly DhParams[] YaskawaGp25 = new[]
        {
            // Motoman GP25 — габариты под horizontal reach 1730 мм (flyer). Уточнять с заводским CAD.
            new DhParams(150, 505, Math.PI / 2, 0),
            new DhParams(760, 0, 0, 0),
            new DhParams(140, 0, Math.PI / 2, 0),
            new DhParams(0, 720, -Math.PI / 2, 0),
            new DhParams(0, 0, Math.PI / 2, 0),
            new DhParams(0, 100, 0, 0),
        };

        public static DhParams[] GetDhForRobot(string name)
        {
            var n = name ?? "";
            if (n.Contains("GP25", StringComparison.OrdinalIgnoreCase) ||
                (n.Contains("Yaskawa", StringComparison.OrdinalIgnoreCase) && n.Contains("GP25", StringComparison.OrdinalIgnoreCase)))
                return YaskawaGp25;
            if (n.Contains("KUKA", StringComparison.OrdinalIgnoreCase) || n.Contains("KR6", StringComparison.OrdinalIgnoreCase)) return KukaKR6;
            if (n.Contains("ABB", StringComparison.OrdinalIgnoreCase) || n.Contains("IRB", StringComparison.OrdinalIgnoreCase)) return AbbIRB120;
            if (n.Contains("Fanuc", StringComparison.OrdinalIgnoreCase) || n.Contains("LR Mate", StringComparison.OrdinalIgnoreCase)) return FanucLRMate;
            if (n.Contains("UR", StringComparison.OrdinalIgnoreCase) || n.Contains("Universal", StringComparison.OrdinalIgnoreCase)) return UR5;
            if (n.Contains("Yaskawa", StringComparison.OrdinalIgnoreCase) || n.Contains("Motoman", StringComparison.OrdinalIgnoreCase))
                return YaskawaGp25;
            return DefaultDh;
        }

        private static void RotZ(double theta, double[,] out4x4)
        {
            double c = Math.Cos(theta), s = Math.Sin(theta);
            out4x4[0, 0] = c; out4x4[0, 1] = -s; out4x4[0, 2] = 0; out4x4[0, 3] = 0;
            out4x4[1, 0] = s; out4x4[1, 1] = c;  out4x4[1, 2] = 0; out4x4[1, 3] = 0;
            out4x4[2, 0] = 0; out4x4[2, 1] = 0;  out4x4[2, 2] = 1; out4x4[2, 3] = 0;
            out4x4[3, 0] = 0; out4x4[3, 1] = 0;  out4x4[3, 2] = 0; out4x4[3, 3] = 1;
        }

        private static void Trans(double x, double y, double z, double[,] out4x4)
        {
            out4x4[0, 0] = 1; out4x4[0, 1] = 0; out4x4[0, 2] = 0; out4x4[0, 3] = x;
            out4x4[1, 0] = 0; out4x4[1, 1] = 1; out4x4[1, 2] = 0; out4x4[1, 3] = y;
            out4x4[2, 0] = 0; out4x4[2, 1] = 0; out4x4[2, 2] = 1; out4x4[2, 3] = z;
            out4x4[3, 0] = 0; out4x4[3, 1] = 0; out4x4[3, 2] = 0; out4x4[3, 3] = 1;
        }

        private static void RotX(double alpha, double[,] out4x4)
        {
            double c = Math.Cos(alpha), s = Math.Sin(alpha);
            out4x4[0, 0] = 1; out4x4[0, 1] = 0;  out4x4[0, 2] = 0;  out4x4[0, 3] = 0;
            out4x4[1, 0] = 0; out4x4[1, 1] = c;  out4x4[1, 2] = -s; out4x4[1, 3] = 0;
            out4x4[2, 0] = 0; out4x4[2, 1] = s;  out4x4[2, 2] = c;  out4x4[2, 3] = 0;
            out4x4[3, 0] = 0; out4x4[3, 1] = 0;  out4x4[3, 2] = 0;  out4x4[3, 3] = 1;
        }

        private static void Mul4x4(double[,] a, double[,] b, double[,] result)
        {
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    result[i, j] = 0;
                    for (int k = 0; k < 4; k++)
                        result[i, j] += a[i, k] * b[k, j];
                }
        }

        private static void DhLink(double theta, double d, double a, double alpha, double[,] outT)
        {
            var rz = new double[4, 4];
            var tz = new double[4, 4];
            var tx = new double[4, 4];
            var rx = new double[4, 4];
            var tmp = new double[4, 4];

            RotZ(theta, rz);
            Trans(0, 0, d, tz);
            Trans(a, 0, 0, tx);
            RotX(alpha, rx);

            Mul4x4(rz, tz, tmp);
            Mul4x4(tmp, tx, rz);
            Mul4x4(rz, rx, outT);
        }

        private static (double Rx, double Ry, double Rz) Rot3ToRpy(double[,] R)
        {
            double sy = Math.Sqrt(R[0, 0] * R[0, 0] + R[1, 0] * R[1, 0]);
            const double eps = 1e-6;
            if (sy >= eps)
            {
                double rx = Math.Atan2(R[2, 1], R[2, 2]);
                double ry = Math.Atan2(-R[2, 0], sy);
                double rz = Math.Atan2(R[1, 0], R[0, 0]);
                return (Math.Round(rx * 180.0 / Math.PI, 6), Math.Round(ry * 180.0 / Math.PI, 6), Math.Round(rz * 180.0 / Math.PI, 6));
            }
            double rx2 = Math.Atan2(-R[1, 2], R[1, 1]);
            double ry2 = Math.Atan2(-R[2, 0], sy);
            return (Math.Round(rx2 * 180.0 / Math.PI, 6), Math.Round(ry2 * 180.0 / Math.PI, 6), 0);
        }

        /// <summary>
        /// Прямая кинематика: углы суставов (градусы) и DH-параметры → позиция TCP, RPY, позиции звеньев.
        /// </summary>
        public static FkResult FkFull(IReadOnlyList<double> jointsDeg, IReadOnlyList<DhParams>? dhParams = null)
        {
            var dh = dhParams ?? DefaultDh;
            var T = new double[4, 4];
            T[0, 0] = T[1, 1] = T[2, 2] = T[3, 3] = 1;

            var linkPositions = new List<(double X, double Y, double Z)>();
            linkPositions.Add((T[0, 3], T[1, 3], T[2, 3]));

            for (int i = 0; i < NumJoints; i++)
            {
                var p = i < dh.Count ? dh[i] : DefaultDh[i];
                double theta = (Math.PI / 180.0) * jointsDeg[i] + p.ThetaOffset;
                var Ti = new double[4, 4];
                DhLink(theta, p.D, p.A, p.Alpha, Ti);
                var Tnew = new double[4, 4];
                Mul4x4(T, Ti, Tnew);
                T = Tnew;
                linkPositions.Add((T[0, 3], T[1, 3], T[2, 3]));
            }

            var R = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    R[i, j] = T[i, j];

            var rpy = Rot3ToRpy(R);
            return new FkResult
            {
                TcpPos = (T[0, 3], T[1, 3], T[2, 3]),
                TcpRpyDeg = rpy,
                T = T,
                LinkPositions = linkPositions
            };
        }

        /// <summary>Только позиция TCP (x, y, z) в мм.</summary>
        public static (double X, double Y, double Z) FkTcp(IReadOnlyList<double> jointsDeg, IReadOnlyList<DhParams>? dhParams = null)
        {
            var r = FkFull(jointsDeg, dhParams);
            return r.TcpPos;
        }

        /// <summary>
        /// Обратная кинематика: позиция TCP (мм). Метод Левенберга — Марквардта
        /// (Damped Least Squares) на полном позиционном Якобиане 3×6 с адаптивным
        /// демпфированием и обратным поиском шага. Возвращает лучшее найденное решение.
        /// </summary>
        public static bool SolveIkPosition(
            (double X, double Y, double Z) target,
            double[] seed,
            IReadOnlyList<DhParams>? dhParams,
            double[] jointMin,
            double[] jointMax,
            out double[] solved,
            int maxIterations = 60,
            double posEpsMm = 0.05)
        {
            var dh = dhParams ?? DefaultDh;
            var q = ClampToLimits(seed, jointMin, jointMax);
            double damping = 0.05;
            int stagnant = 0;
            double bestErr = double.MaxValue;
            var bestQ = q.ToArray();

            for (int iter = 0; iter < maxIterations; iter++)
            {
                var fk = FkFull(q, dh).TcpPos;
                double ex = target.X - fk.X, ey = target.Y - fk.Y, ez = target.Z - fk.Z;
                double err = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                if (err < bestErr - 1e-9) { bestErr = err; bestQ = q.ToArray(); stagnant = 0; }
                else stagnant++;
                if (err < posEpsMm) { solved = q; return true; }
                if (stagnant >= 16) break; // застой по лучшему решению — выходим с лучшим

                var e = new[] { ex, ey, ez };
                var J = PositionJacobian(q, fk, dh); // 3×6, мм/град

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    var dq = DampedStep(J, e, 3, damping);
                    var qTry = new double[NumJoints];
                    for (int j = 0; j < NumJoints; j++)
                        qTry[j] = Math.Clamp(q[j] + dq[j], jointMin[j], jointMax[j]);
                    var fkTry = FkFull(qTry, dh).TcpPos;
                    double dx = target.X - fkTry.X, dy = target.Y - fkTry.Y, dz = target.Z - fkTry.Z;
                    double errTry = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (errTry < err)
                    {
                        q = qTry;
                        damping = Math.Max(damping * 0.5, 1e-6);
                        break;
                    }
                    damping = Math.Min(damping * 5.0, 1e6);
                }
            }

            solved = bestQ;
            return bestErr < posEpsMm;
        }

        /// <summary>Численный позиционный Якобиан 3×6 (мм на градус).</summary>
        private static double[,] PositionJacobian(double[] q, (double X, double Y, double Z) fkBase, IReadOnlyList<DhParams> dh)
        {
            const double hd = 1e-3;
            var J = new double[3, NumJoints];
            for (int j = 0; j < NumJoints; j++)
            {
                var qd = q.ToArray();
                qd[j] += hd;
                var p = FkFull(qd, dh).TcpPos;
                J[0, j] = (p.X - fkBase.X) / hd;
                J[1, j] = (p.Y - fkBase.Y) / hd;
                J[2, j] = (p.Z - fkBase.Z) / hd;
            }
            return J;
        }

        /// <summary>
        /// Шаг Damped Least Squares: dq = Jᵀ (J Jᵀ + λ²·diag(J Jᵀ) + εI)⁻¹ e.
        /// m — размерность задачи (3 для позиции, 6 для позиции+ориентации).
        /// </summary>
        private static double[] DampedStep(double[,] J, double[] e, int m, double damping)
        {
            int n = NumJoints;
            var jjt = new double[m, m];
            for (int i = 0; i < m; i++)
                for (int k = 0; k < m; k++)
                {
                    double s = 0;
                    for (int c = 0; c < n; c++) s += J[i, c] * J[k, c];
                    jjt[i, k] = s;
                }
            // Диагональное демпфирование, масштабно-инвариантное относительно единиц Якобиана.
            for (int i = 0; i < m; i++)
            {
                double diag = jjt[i, i];
                if (diag < 1e-9) diag = 1e-9;
                jjt[i, i] = diag + damping * damping * diag + 1e-9;
            }
            var y = SolveLinear(jjt, e, m);
            var dq = new double[n];
            for (int c = 0; c < n; c++)
            {
                double s = 0;
                for (int i = 0; i < m; i++) s += J[i, c] * y[i];
                dq[c] = s;
            }
            return dq;
        }

        /// <summary>Решение плотной симметричной системы A x = b методом Гаусса с частичным выбором ведущего.</summary>
        private static double[] SolveLinear(double[,] a, double[] b, int m)
        {
            var A = new double[m, m];
            var x = new double[m];
            for (int i = 0; i < m; i++)
            {
                for (int k = 0; k < m; k++) A[i, k] = a[i, k];
                x[i] = b[i];
            }
            for (int col = 0; col < m; col++)
            {
                int piv = col;
                double best = Math.Abs(A[col, col]);
                for (int r = col + 1; r < m; r++)
                    if (Math.Abs(A[r, col]) > best) { best = Math.Abs(A[r, col]); piv = r; }
                if (best < 1e-12) continue;
                if (piv != col)
                {
                    for (int k = 0; k < m; k++) { var t = A[col, k]; A[col, k] = A[piv, k]; A[piv, k] = t; }
                    var tb = x[col]; x[col] = x[piv]; x[piv] = tb;
                }
                double diag = A[col, col];
                for (int k = col; k < m; k++) A[col, k] /= diag;
                x[col] /= diag;
                for (int r = 0; r < m; r++)
                {
                    if (r == col) continue;
                    double factor = A[r, col];
                    if (factor == 0) continue;
                    for (int k = col; k < m; k++) A[r, k] -= factor * A[col, k];
                    x[r] -= factor * x[col];
                }
            }
            return x;
        }

        private static double[] ClampToLimits(double[] q, double[] jointMin, double[] jointMax)
        {
            var r = new double[NumJoints];
            for (int i = 0; i < NumJoints; i++)
                r[i] = Math.Clamp(q[i], jointMin[i], jointMax[i]);
            return r;
        }


        /// <summary>
        /// IK с мульти-стартом: текущий seed → home → геометрические seed (азимут цели
        /// × сетка сгибаний локтя) → типичные позы. Возвращает лучшее найденное решение,
        /// даже если ни один запуск не попал в допуск.
        /// </summary>
        public static bool SolveIkPositionWithRetries(
            (double X, double Y, double Z) target,
            double[] seed,
            IReadOnlyList<DhParams>? dhParams,
            double[] jointMin,
            double[] jointMax,
            out double[] solved,
            int maxIterations = 40,
            double posEpsMm = 0.1)
        {
            var dh = dhParams ?? DefaultDh;
            double bestErr = double.MaxValue;
            var best = seed.ToArray();
            foreach (var s in BuildIkSeeds(target, seed, jointMin, jointMax))
            {
                if (SolveIkPosition(target, s, dh, jointMin, jointMax, out var q, maxIterations, posEpsMm))
                {
                    solved = q;
                    return true;
                }
                var p = FkFull(q, dh).TcpPos;
                double dx = target.X - p.X, dy = target.Y - p.Y, dz = target.Z - p.Z;
                double err = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (err < bestErr) { bestErr = err; best = q; }
            }

            solved = best;
            return false;
        }

        private static IEnumerable<double[]> BuildIkSeeds(
            (double X, double Y, double Z) target, double[] primary, double[] jointMin, double[] jointMax)
        {
            yield return ClampToLimits(primary, jointMin, jointMax);
            yield return new double[NumJoints]; // home

            // Геометрический сидинг: J1 = азимут цели; локоть — сетка сгибаний J2/J3.
            // Это то, что отличает надёжный решатель от слепого перебора: начальная
            // поза уже «смотрит» в сторону цели, LM доходит за пару итераций.
            double az = Math.Atan2(target.Y, target.X) * 180.0 / Math.PI;
            double[][] elbow =
            {
                new[] { -70.0, 90.0 }, new[] { -50.0, 70.0 }, new[] { -30.0, 50.0 },
                new[] { -90.0, 130.0 }, new[] { -20.0, 100.0 }, new[] { -60.0, 120.0 },
                new[] { 20.0, 40.0 }, new[] { -100.0, 60.0 },
            };
            foreach (var e in elbow)
            {
                foreach (double a in new[] { az, az + 180.0 })
                {
                    var s = new double[NumJoints];
                    s[0] = NormalizeAngle(a);
                    s[1] = e[0];
                    s[2] = e[1];
                    s[4] = 30.0;
                    yield return ClampToLimits(s, jointMin, jointMax);
                }
            }

            yield return ClampToLimits(new[] { 0.0, -45.0, 60.0, 0.0, 45.0, 0.0 }, jointMin, jointMax);
            var pert = primary.ToArray();
            for (int i = 0; i < NumJoints; i++)
                pert[i] = Math.Clamp(pert[i] + (i % 2 == 0 ? 8 : -8), jointMin[i], jointMax[i]);
            yield return pert;
        }

        private static double NormalizeAngle(double deg)
        {
            while (deg > 180.0) deg -= 360.0;
            while (deg < -180.0) deg += 360.0;
            return deg;
        }

        /// <summary>
        /// Обратная кинематика: позиция + ориентация RPY (градусы).
        /// Взвешенный Левенберг — Марквардт на полном Якобиане 6×6 (мм и градусы
        /// нормализуются своими допусками, чтобы мешающие единицы не портили обусловленность).
        /// </summary>
        public static bool SolveIkFull(
            (double X, double Y, double Z) targetPos,
            (double Rx, double Ry, double Rz) targetRpyDeg,
            double[] seed,
            IReadOnlyList<DhParams>? dhParams,
            double[] jointMin,
            double[] jointMax,
            out double[] solved,
            int maxIterations = 80,
            double posEpsMm = 0.4,
            double rotEpsDeg = 0.4)
        {
            var dh = dhParams ?? DefaultDh;
            var q = ClampToLimits(seed, jointMin, jointMax);
            var targetR = RpyDegToRot3(targetRpyDeg);
            var w = new[] { 1.0 / posEpsMm, 1.0 / posEpsMm, 1.0 / posEpsMm, 1.0 / rotEpsDeg, 1.0 / rotEpsDeg, 1.0 / rotEpsDeg };
            double damping = 0.05;
            int stagnant = 0;

            double PosErr(double[] qq) { var p = FkFull(qq, dh).TcpPos; double a = targetPos.X - p.X, b = targetPos.Y - p.Y, c = targetPos.Z - p.Z; return Math.Sqrt(a * a + b * b + c * c); }
            double Weighted(double[] qq)
            {
                var fk = FkFull(qq, dh);
                double ex = targetPos.X - fk.TcpPos.X, ey = targetPos.Y - fk.TcpPos.Y, ez = targetPos.Z - fk.TcpPos.Z;
                var (erx, ery, erz) = RotErrorDeg(fk.T, targetR);
                return Math.Sqrt(w[0] * w[0] * ex * ex + w[1] * w[1] * ey * ey + w[2] * w[2] * ez * ez +
                                 w[3] * w[3] * erx * erx + w[4] * w[4] * ery * ery + w[5] * w[5] * erz * erz);
            }

            double bestCost = double.MaxValue;
            var bestQ = q.ToArray();

            for (int iter = 0; iter < maxIterations; iter++)
            {
                var fk = FkFull(q, dh);
                double posErr = Math.Sqrt(Math.Pow(targetPos.X - fk.TcpPos.X, 2) + Math.Pow(targetPos.Y - fk.TcpPos.Y, 2) + Math.Pow(targetPos.Z - fk.TcpPos.Z, 2));
                var (erx, ery, erz) = RotErrorDeg(fk.T, targetR);
                double rotErr = Math.Sqrt(erx * erx + ery * ery + erz * erz);
                double cost = Weighted(q);
                if (cost < bestCost - 1e-9) { bestCost = cost; bestQ = q.ToArray(); stagnant = 0; }
                else stagnant++;
                if (posErr < posEpsMm && rotErr < rotEpsDeg) { solved = q; return true; }
                if (stagnant >= 16) break;

                var e = new[] { targetPos.X - fk.TcpPos.X, targetPos.Y - fk.TcpPos.Y, targetPos.Z - fk.TcpPos.Z, erx, ery, erz };
                var J = FullJacobian(q, fk, dh);
                // Взвешиваем строки (задача) на w: Jw = W·J, ew = W·e.
                var Jw = new double[6, NumJoints];
                var ew = new double[6];
                for (int i = 0; i < 6; i++)
                {
                    ew[i] = e[i] * w[i];
                    for (int c = 0; c < NumJoints; c++) Jw[i, c] = J[i, c] * w[i];
                }

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    var dq = DampedStep(Jw, ew, 6, damping);
                    var qTry = new double[NumJoints];
                    for (int j = 0; j < NumJoints; j++)
                        qTry[j] = Math.Clamp(q[j] + dq[j], jointMin[j], jointMax[j]);
                    if (Weighted(qTry) < cost)
                    {
                        q = qTry;
                        damping = Math.Max(damping * 0.5, 1e-6);
                        break;
                    }
                    damping = Math.Min(damping * 5.0, 1e6);
                }
            }

            solved = bestQ;
            double sp = PosErr(bestQ);
            var (brx, bry, brz) = RotErrorDeg(FkFull(bestQ, dh).T, targetR);
            return sp < posEpsMm && Math.Sqrt(brx * brx + bry * bry + brz * brz) < rotEpsDeg;
        }

        /// <summary>Полный Якобиан 6×6: позиции (мм/град) + ориентация RPY (град/град).</summary>
        private static double[,] FullJacobian(double[] q, FkResult fkBase, IReadOnlyList<DhParams> dh)
        {
            const double hd = 1e-3;
            var J = new double[6, NumJoints];
            for (int j = 0; j < NumJoints; j++)
            {
                var qd = q.ToArray();
                qd[j] += hd;
                var fd = FkFull(qd, dh);
                J[0, j] = (fd.TcpPos.X - fkBase.TcpPos.X) / hd;
                J[1, j] = (fd.TcpPos.Y - fkBase.TcpPos.Y) / hd;
                J[2, j] = (fd.TcpPos.Z - fkBase.TcpPos.Z) / hd;
                var (drx, dry, drz) = RotErrorDeg(fd.T, fkBase.T);
                J[3, j] = drx / hd;
                J[4, j] = dry / hd;
                J[5, j] = drz / hd;
            }
            return J;
        }


        private static double[,] RpyDegToRot3((double Rx, double Ry, double Rz) rpy)
        {
            double rx = rpy.Rx * Math.PI / 180, ry = rpy.Ry * Math.PI / 180, rz = rpy.Rz * Math.PI / 180;
            var cx = Math.Cos(rx); var sx = Math.Sin(rx);
            var cy = Math.Cos(ry); var sy = Math.Sin(ry);
            var cz = Math.Cos(rz); var sz = Math.Sin(rz);
            var R = new double[3, 3];
            R[0, 0] = cz * cy; R[0, 1] = cz * sy * sx - sz * cx; R[0, 2] = cz * sy * cx + sz * sx;
            R[1, 0] = sz * cy; R[1, 1] = sz * sy * sx + cz * cx; R[1, 2] = sz * sy * cx - cz * sx;
            R[2, 0] = -sy; R[2, 1] = cy * sx; R[2, 2] = cy * cx;
            return R;
        }

        private static (double Rx, double Ry, double Rz) RotErrorDeg(double[,] currentT, double[,] targetR)
        {
            var Rc = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    Rc[i, j] = currentT[i, j];
            var Re = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    Re[i, j] = 0;
                    for (int k = 0; k < 3; k++)
                        Re[i, j] += targetR[i, k] * Rc[k, j];
                }
            var rpy = Rot3ToRpy(Re);
            return rpy;
        }

        /// <summary>Проверка достижимости TCP: радиус + joint limits через IK.</summary>
        public static ReachResult CheckReach(
            (double X, double Y, double Z) target,
            IReadOnlyList<DhParams>? dhParams,
            double[] jointMin,
            double[] jointMax,
            double maxReachMm,
            double[]? seed = null)
        {
            // Рабочий объём ограничиваем по ГОРИЗОНТАЛЬНОМУ радиусу (это и есть
            // паспортный horizontal reach), а не по сфере от основания — иначе точки
            // высоко/низко у базы ложно считаются недостижимыми. Точность даёт IK ниже.
            double horizontal = Math.Sqrt(target.X * target.X + target.Y * target.Y);
            double radial3 = Math.Sqrt(horizontal * horizontal + target.Z * target.Z);
            double ceiling = maxReachMm > 0 ? maxReachMm * 2.2 : double.MaxValue; // грубый 3D-потолок вытяжки
            if (maxReachMm > 0 && (horizontal > maxReachMm * 1.05 || radial3 > ceiling))
            {
                return new ReachResult
                {
                    Reachable = false,
                    Reason = $"Вне рабочего объёма: горизонт. радиус {horizontal:F0} мм (reach {maxReachMm:F0} мм)"
                };
            }

            seed ??= new double[NumJoints];
            bool ok = SolveIkPositionWithRetries(target, seed, dhParams, jointMin, jointMax, out var q);
            if (!ok)
            {
                return new ReachResult
                {
                    Reachable = false,
                    Reason = "IK не сошлась (попробуйте joint jog ближе к цели)",
                    JointsDeg = q
                };
            }

            for (int i = 0; i < NumJoints; i++)
            {
                if (q[i] < jointMin[i] - 0.5 || q[i] > jointMax[i] + 0.5)
                {
                    return new ReachResult
                    {
                        Reachable = false,
                        Reason = $"Сустав J{i + 1}={q[i]:F1} вне лимитов",
                        JointsDeg = q
                    };
                }
            }

            return new ReachResult { Reachable = true, Reason = "OK", JointsDeg = q };
        }

        /// <summary>
        /// Проверка позиционной сингулярности по полному Якобиану 3×6: мера
        /// manipulability = det(J·Jᵀ)/(trace/3)³ ∈ [0,1] (инвариантна к единицам и
        /// учитывает влияние всех шести осей на позицию TCP). Плюс отдельная эвристика
        /// сингулярности сферического запястья (ось J5 ≈ 0/180°).
        /// </summary>
        public static SingularityResult CheckSingularity(
            IReadOnlyList<double> jointsDeg,
            IReadOnlyList<DhParams>? dhParams = null,
            double conditionThresh = 1e-3)
        {
            var dh = dhParams ?? DefaultDh;
            var q = jointsDeg.ToArray();
            var fk = FkFull(q, dh);
            var J = PositionJacobian(q, fk.TcpPos, dh); // 3×6, мм/град

            // A = J Jᵀ (3×3, симметричная). det(A) = σ1²σ2²σ3² — квадрат объёма маневренности.
            double a00 = 0, a01 = 0, a02 = 0, a11 = 0, a12 = 0, a22 = 0;
            for (int c = 0; c < NumJoints; c++)
            {
                a00 += J[0, c] * J[0, c]; a01 += J[0, c] * J[1, c]; a02 += J[0, c] * J[2, c];
                a11 += J[1, c] * J[1, c]; a12 += J[1, c] * J[2, c]; a22 += J[2, c] * J[2, c];
            }
            double det = a00 * (a11 * a22 - a12 * a12) - a01 * (a01 * a22 - a12 * a02) + a02 * (a01 * a12 - a11 * a02);
            double scale = (a00 + a11 + a22) / 3.0;
            double invariant = scale > 1e-12 ? det / (scale * scale * scale) : 0.0;
            invariant = Math.Clamp(invariant, 0.0, 1.0);

            bool wrist = Math.Abs(Math.Sin(q[4] * Math.PI / 180.0)) < 0.05; // ось запястья J5 ≈ 0/180°
            bool degenerate = invariant < conditionThresh;
            bool singular = degenerate || wrist;
            return new SingularityResult
            {
                Singular = singular,
                JacobianDetProxy = invariant,
                Reason = singular
                    ? (wrist ? "Wrist singularity (J5≈0/180°)" : $"Позиционная сингулярность (manipulability={invariant:E2})")
                    : "OK"
            };
        }
    }

    public sealed class ReachResult
    {
        public bool Reachable { get; set; }
        public string Reason { get; set; } = "";
        public double[]? JointsDeg { get; set; }
    }

    public sealed class SingularityResult
    {
        public bool Singular { get; set; }
        public double JacobianDetProxy { get; set; }
        public string Reason { get; set; } = "";
    }
}
