import { useCallback, useMemo, useState } from 'react';
import { AgGridReact } from 'ag-grid-react';
import type { ColDef } from 'ag-grid-community';
import { ModuleRegistry, ClientSideRowModelModule } from 'ag-grid-community';
import { api } from '../api/client';
import type { Patient } from '../api/client';

ModuleRegistry.registerModules([ClientSideRowModelModule]);

const PAGE_SIZE = 50;

const columns: ColDef<Patient>[] = [
  { field: 'id',        headerName: 'ID',        width: 90 },
  { field: 'firstName', headerName: 'First Name', flex: 1 },
  { field: 'lastName',  headerName: 'Last Name',  flex: 1 },
  { field: 'email',     headerName: 'Email',      flex: 2 },
  { field: 'phone',     headerName: 'Phone',      flex: 1 },
  {
    field: 'dateOfBirth', headerName: 'DOB', flex: 1,
    valueFormatter: p => p.value ? new Date(p.value).toLocaleDateString() : '',
  },
  {
    field: 'isActive', headerName: 'Active', width: 90,
    valueFormatter: p => p.value ? 'Yes' : 'No',
    cellStyle: p => ({ color: p.value ? '#16a34a' : '#dc2626', fontWeight: 600 }),
  },
];

export default function PatientsPagedGridPage() {
  const [rows, setRows]           = useState<Patient[]>([]);
  const [page, setPage]           = useState(1);
  const [totalPages, setTotal]    = useState(0);
  const [totalCount, setCount]    = useState(0);
  const [loading, setLoading]     = useState(false);
  const [error, setError]         = useState('');
  const [jumpInput, setJumpInput] = useState('');

  const loadPage = useCallback(async (p: number) => {
    setLoading(true);
    setError('');
    try {
      const data = await api.getPatientsPage(p, PAGE_SIZE);
      setRows(data.items);
      setPage(data.page);
      setTotal(data.totalPages);
      setCount(data.totalCount);
    } catch {
      setError('Failed to load page.');
    } finally {
      setLoading(false);
    }
  }, []);

  // load first page on mount
  useMemo(() => { loadPage(1); }, []);

  function handleJump() {
    const n = parseInt(jumpInput, 10);
    if (!isNaN(n) && n >= 1 && n <= totalPages) loadPage(n);
  }

  return (
    <div>
      <h2>Patients — Server-Side Pages <span className="badge badge-admin">Offset pagination</span></h2>
      <p className="grid-hint">
        {totalCount > 0 && <><strong>{totalCount.toLocaleString()}</strong> total patients — page <strong>{page}</strong> of <strong>{totalPages.toLocaleString()}</strong></>}
      </p>

      <div className="pager">
        <button onClick={() => loadPage(1)}        disabled={page === 1 || loading}>« First</button>
        <button onClick={() => loadPage(page - 1)} disabled={page === 1 || loading}>‹ Prev</button>
        <span className="pager-info">Page {page} / {totalPages.toLocaleString()}</span>
        <button onClick={() => loadPage(page + 1)} disabled={page === totalPages || loading}>Next ›</button>
        <button onClick={() => loadPage(totalPages)} disabled={page === totalPages || loading}>Last »</button>
        <input
          type="number" min={1} max={totalPages}
          value={jumpInput}
          onChange={e => setJumpInput(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && handleJump()}
          placeholder="Jump to…"
          className="jump-input"
        />
        <button onClick={handleJump} disabled={loading}>Go</button>
      </div>

      {error && <p className="error">{error}</p>}

      <div className="ag-theme-alpine grid-container">
        <AgGridReact
          columnDefs={columns}
          rowData={loading ? [] : rows}
          overlayLoadingTemplate='<span>Loading...</span>'
          loading={loading}
        />
      </div>
    </div>
  );
}
