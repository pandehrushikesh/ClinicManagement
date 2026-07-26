import { useCallback, useMemo, useRef } from 'react';
import { AgGridReact } from 'ag-grid-react';
import type { IDatasource, IGetRowsParams, ColDef } from 'ag-grid-community';
import { ModuleRegistry, InfiniteRowModelModule, ClientSideRowModelModule } from 'ag-grid-community';
import { api } from '../api/client';
import type { Patient } from '../api/client';

ModuleRegistry.registerModules([InfiniteRowModelModule, ClientSideRowModelModule]);

const PAGE_SIZE = 50;

const columns: ColDef<Patient>[] = [
  { field: 'id',        headerName: 'ID',         width: 90 },
  { field: 'firstName', headerName: 'First Name',  flex: 1 },
  { field: 'lastName',  headerName: 'Last Name',   flex: 1 },
  { field: 'email',     headerName: 'Email',       flex: 2 },
  { field: 'phone',     headerName: 'Phone',       flex: 1 },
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

export default function PatientsInfiniteScrollPage() {
  const lastIdRef = useRef(0);

  const datasource: IDatasource = useMemo(() => ({
    getRows: async (params: IGetRowsParams) => {
      try {
        // reset cursor on first block
        if (params.startRow === 0) lastIdRef.current = 0;

        const data = await api.getPatientsKeyset(lastIdRef.current, PAGE_SIZE);
        const rows = data.items;

        if (rows.length > 0)
          lastIdRef.current = rows[rows.length - 1].id;

        const lastRow = rows.length < PAGE_SIZE ? params.startRow + rows.length : -1;
        params.successCallback(rows, lastRow);
      } catch {
        params.failCallback();
      }
    },
  }), []);

  return (
    <div>
      <h2>Patients — Infinite Scroll <span className="badge badge-staff">Keyset pagination</span></h2>
      <p className="grid-hint">Scroll down to load more rows. Only ~50 rows fetched per request.</p>
      <div className="ag-theme-alpine grid-container">
        <AgGridReact
          columnDefs={columns}
          rowModelType="infinite"
          datasource={datasource}
          cacheBlockSize={PAGE_SIZE}
          maxBlocksInCache={20}
          rowBuffer={10}
          infiniteInitialRowCount={5_000_000}
        />
      </div>
    </div>
  );
}
