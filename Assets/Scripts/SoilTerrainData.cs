using System;

public enum SoilCellState : byte { Solid, Open }

/// <summary>Value data only; future hardness/progress/quantity belong here, not in Tile objects.</summary>
[Serializable]
public struct SoilCellData
{
    public SoilCellState State { get; internal set; }
    public bool IsProtected { get; internal set; }
    public float ExcavationProgress { get; internal set; }
    public float RequiredExcavationWork { get; internal set; }
}

public readonly struct SoilCellCoordinate
{
    public readonly int X, Y;
    public SoilCellCoordinate(int x, int y) { X = x; Y = y; }
}

/// <summary>Authoritative terrain state independent of Unity rendering or physics.</summary>
public sealed class SoilTerrainData
{
    private readonly SoilCellData[] cells;
    private readonly UnityEngine.Object[] reservations;
    public int Width { get; }
    public int Height { get; }
    public event Action<int, int> CellChanged;
    public event Action<int, int> ExcavationProgressChanged;
    public SoilTerrainData(int width, int height, float requiredExcavationWork = 1f)
    {
        if (width < 1 || height < 1 || (long)width * height > 1000000)
            throw new ArgumentOutOfRangeException(nameof(width), "Terrain dimensions must contain 1 to 1,000,000 cells.");
        if (!(requiredExcavationWork > 0f) || float.IsInfinity(requiredExcavationWork)) throw new ArgumentOutOfRangeException(nameof(requiredExcavationWork));
        Width = width; Height = height;
        cells = new SoilCellData[width * height];
        reservations = new UnityEngine.Object[cells.Length];
        for (int i=0;i<cells.Length;i++) cells[i] = new SoilCellData { RequiredExcavationWork = requiredExcavationWork };
    }
    // Main-thread check and assignment form a single reservation operation.
    public UnityEngine.Object ReservationOwner(int x, int y)
    {
        if (!Contains(x,y)) return null;
        int i=x+y*Width;
        var owner=reservations[i];
        if (owner == null || (owner is UnityEngine.Behaviour b && !b.isActiveAndEnabled)) reservations[i]=null;
        return reservations[i];
    }
    public bool TryReserve(int x,int y,UnityEngine.Object owner)
    {
        if (owner == null || !IsSolid(x,y) || IsProtected(x,y)) return false;
        var current=ReservationOwner(x,y);
        if (current != null && current != owner) return false;
        reservations[x+y*Width]=owner; return true;
    }
    public void ReleaseReservation(int x,int y,UnityEngine.Object owner)
    {
        if (Contains(x,y) && reservations[x+y*Width] == owner) reservations[x+y*Width]=null;
    }
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public bool TryGetCell(int x, int y, out SoilCellData cell)
    { cell = Contains(x, y) ? cells[x + y * Width] : default; return Contains(x, y); }
    public bool IsSolid(int x, int y) => Contains(x, y) && cells[x + y * Width].State == SoilCellState.Solid;
    public bool IsExcavated(int x, int y) => Contains(x, y) && cells[x + y * Width].State == SoilCellState.Open;
    public bool IsProtected(int x, int y) => Contains(x, y) && cells[x + y * Width].IsProtected;
    public void CreateEntranceChamber(int centerX, int centerY, int width, int height)
    {
        if (!Contains(centerX, centerY) || width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(centerX));
        int left = centerX - width / 2, bottom = centerY - height / 2;
        for (int y = bottom; y < bottom + height; y++) for (int x = left; x < left + width; x++)
        {
            if (!Contains(x, y)) continue;
            reservations[x+y*Width]=null;
            cells[x + y * Width] = new SoilCellData { State = SoilCellState.Open, IsProtected = true, RequiredExcavationWork = cells[x+y*Width].RequiredExcavationWork, ExcavationProgress = cells[x+y*Width].RequiredExcavationWork };
            CellChanged?.Invoke(x, y);
        }
    }
    public bool TryExcavate(int x, int y)
    {
        if (!IsSolid(x, y) || IsProtected(x, y)) return false;
        reservations[x+y*Width]=null;
        var cell = cells[x+y*Width];cell.State=SoilCellState.Open;cell.ExcavationProgress=cell.RequiredExcavationWork;cells[x+y*Width]=cell;
        CellChanged?.Invoke(x, y);
        return true;
    }
    public bool AddExcavationWork(int x, int y, float work, UnityEngine.Object owner = null)
    {
        if (!(work > 0f) || float.IsInfinity(work) || !IsSolid(x,y) || IsProtected(x,y) || !BordersOpenSpace(x,y)) return false;
        var reserved=ReservationOwner(x,y);
        if (reserved != null && reserved != owner) return false;
        int index=x+y*Width;var cell=cells[index];
        cell.ExcavationProgress=Math.Min(cell.RequiredExcavationWork,cell.ExcavationProgress+work);cells[index]=cell;
        // Calls share one main-thread state transition; later contributors see Open.
        if(cell.ExcavationProgress>=cell.RequiredExcavationWork) return TryExcavate(x,y);
        ExcavationProgressChanged?.Invoke(x,y);return true;
    }
    public int GetNeighbors(int x, int y, SoilCellCoordinate[] results)
    {
        if (results == null || results.Length < 4) throw new ArgumentException("Provide a reusable buffer of at least four cells.", nameof(results));
        if (!Contains(x, y)) return 0;
        int count = 0;
        if (Contains(x - 1, y)) results[count++] = new SoilCellCoordinate(x - 1, y);
        if (Contains(x + 1, y)) results[count++] = new SoilCellCoordinate(x + 1, y);
        if (Contains(x, y - 1)) results[count++] = new SoilCellCoordinate(x, y - 1);
        if (Contains(x, y + 1)) results[count++] = new SoilCellCoordinate(x, y + 1);
        return count;
    }
    public bool BordersOpenSpace(int x, int y) => IsSolid(x, y) &&
        (IsExcavated(x - 1, y) || IsExcavated(x + 1, y) || IsExcavated(x, y - 1) || IsExcavated(x, y + 1));
}
