import { useState } from 'react';
import { request } from './api';

function Grid({ label, headers, rows }) {
  if (!rows.length) return <p className="empty">No records to display.</p>;
  return <div className="table-scroll" role="region" aria-label={label} tabIndex={0}>
    <table><thead><tr>{headers.map(header => <th key={header} scope="col">{header}</th>)}</tr></thead>
      <tbody>{rows.map(([key, ...cells]) => (
        <tr key={key}>{cells.map((cell, index) => <td key={index}>{cell}</td>)}</tr>
      ))}</tbody>
    </table>
  </div>;
}

export function Balances({ rows }) {
  return <Grid label="Stock balances" headers={['SKU', 'Product', 'Warehouse', 'On hand', 'Reorder point', 'Status']}
    rows={rows.map(row => [
      row.itemId + row.warehouseId, row.sku, row.product, row.location, row.onHand, row.reorderPoint,
      <span className={row.low ? 'chip low' : 'chip'}>{row.low ? 'Low stock' : 'In stock'}</span>,
    ])} />;
}

export function History({ rows }) {
  return <Grid label="Stock movement history" headers={['Time', 'Product', 'Warehouse', 'Movement', 'Balance', 'Recorded by']}
    rows={rows.map(row => [
      row.id, new Date(row.recordedAt).toLocaleString(), row.product, row.location,
      <span className={row.change < 0 ? 'chip out' : 'chip'}>{row.change > 0 ? '+' : ''}{row.change}</span>,
      row.resultingBalance, row.login,
    ])} />;
}

function Feedback({ message }) {
  if (!message) return null;
  return <p className={message.error ? 'notice' : 'success'} role={message.error ? 'alert' : 'status'}>{message.text}</p>;
}

export function Catalog({ kind, rows, admin, refresh }) {
  const [edit, setEdit] = useState(null);
  const [query, setQuery] = useState('');
  const [message, setMessage] = useState(null);
  const [busy, setBusy] = useState(false);
  const product = kind === 'products';
  const label = product ? 'product' : 'warehouse';
  const code = product ? 'sku' : 'code';
  const path = product ? '/items' : '/warehouses';
  const filtered = rows.filter(row => (row[code] + ' ' + row.name).toLowerCase().includes(query.trim().toLowerCase()));

  async function save(event) {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(event.currentTarget));
    if (product) data.reorderPoint = Number(data.reorderPoint);
    setBusy(true);
    setMessage(null);
    try {
      await request(edit.id ? path + '/' + edit.id : path, { method: edit.id ? 'PUT' : 'POST', data });
      setEdit(null);
      refresh();
      setMessage({ text: 'Saved.' });
    } catch (failure) {
      setMessage({ error: true, text: failure.message });
    } finally {
      setBusy(false);
    }
  }

  async function remove(row) {
    if (!window.confirm('Delete ' + row.name + '?')) return;
    setBusy(true);
    setMessage(null);
    try {
      await request(path + '/' + row.id, { method: 'DELETE' });
      setEdit(null);
      refresh();
      setMessage({ text: 'Deleted.' });
    } catch (failure) {
      setMessage({ error: true, text: failure.message });
    } finally {
      setBusy(false);
    }
  }

  const caption = product ? 'SKU' : 'Code';
  return <section className="panel">
    <div className="toolbar">
      <input type="search" aria-label={'Search ' + kind} placeholder={'Search ' + kind} value={query} onChange={event => setQuery(event.target.value)} />
      {admin && <button disabled={busy} onClick={() => { setMessage(null); setEdit({}); }}>Add {label}</button>}
    </div>
    <Feedback message={message}/>
    {edit && <form className="inline-form" key={edit.id || 'new'} onSubmit={save}>
      <label>{caption}<input name={code} defaultValue={edit[code]} maxLength={40} required /></label>
      <label>Name<input name="name" defaultValue={edit.name} maxLength={120} required /></label>
      {product && <label>Reorder point<input name="reorderPoint" type="number" min="0" max="2147483647" step="1" defaultValue={edit.reorderPoint ?? 0} required /></label>}
      <div className="actions"><button disabled={busy}>Save</button><button className="quiet" type="button" disabled={busy} onClick={() => setEdit(null)}>Cancel</button></div>
    </form>}
    <Grid label={kind} headers={[caption, 'Name', ...(product ? ['Reorder point'] : []), ...(admin ? ['Actions'] : [])]}
      rows={filtered.map(row => [
        row.id, row[code], row.name, ...(product ? [row.reorderPoint] : []),
        ...(admin ? [<div className="actions">
          <button className="quiet" disabled={busy} onClick={() => { setMessage(null); setEdit(row); }}>Edit</button>
          <button className="quiet danger" disabled={busy} onClick={() => remove(row)}>Delete</button>
        </div>] : []),
      ])} />
  </section>;
}

export function StockForm({ items, warehouses, refresh }) {
  const [message, setMessage] = useState(null);
  const [busy, setBusy] = useState(false);
  async function record(event) {
    event.preventDefault();
    const form = event.currentTarget;
    const fields = new FormData(form);
    const quantity = Number(fields.get('quantity'));
    setBusy(true);
    setMessage(null);
    try {
      const result = await request('/movements', {
        method: 'POST',
        data: { itemId: fields.get('itemId'), warehouseId: fields.get('warehouseId'), change: fields.get('direction') === 'out' ? -quantity : quantity },
      });
      form.reset();
      setMessage({ text: 'Movement recorded. On hand ' + result.onHand + '.' });
      refresh();
    } catch (failure) {
      setMessage({ error: true, text: failure.message });
    } finally {
      setBusy(false);
    }
  }
  return <section className="panel">
    <h2>Record stock movement</h2>
    <Feedback message={message}/>
    {(!items.length || !warehouses.length) ? <p className="empty">Add a product and a warehouse to get started.</p> :
      <form onSubmit={record} className="inline-form">
        <label>Product<select name="itemId" required defaultValue=""><option value="" disabled>Select a product</option>{items.map(item => <option key={item.id} value={item.id}>{item.sku} · {item.name}</option>)}</select></label>
        <label>Warehouse<select name="warehouseId" required defaultValue=""><option value="" disabled>Select a warehouse</option>{warehouses.map(warehouse => <option key={warehouse.id} value={warehouse.id}>{warehouse.code} · {warehouse.name}</option>)}</select></label>
        <label>Direction<select name="direction"><option value="in">Stock in</option><option value="out">Stock out</option></select></label>
        <label>Units<input name="quantity" type="number" min="1" max="2147483647" step="1" required /></label>
        <button disabled={busy}>Record movement</button>
      </form>}
  </section>;
}

export function AccountForm() {
  const [message, setMessage] = useState(null);
  const [busy, setBusy] = useState(false);
  async function create(event) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = Object.fromEntries(new FormData(form));
    setBusy(true);
    setMessage(null);
    try {
      const account = await request('/accounts', { method: 'POST', data });
      form.reset();
      setMessage({ text: 'Account created for ' + account.login + '.' });
    } catch (failure) {
      setMessage({ error: true, text: failure.message });
    } finally {
      setBusy(false);
    }
  }
  return <section className="panel">
    <h2>Create a user</h2>
    <Feedback message={message}/>
    <form className="inline-form" onSubmit={create}>
      <label>Username<input name="login" autoComplete="off" pattern="[a-zA-Z0-9._\-]{3,64}" required /></label>
      <label>Password<input name="password" type="password" autoComplete="new-password" minLength={12} maxLength={128} required /></label>
      <label>Role<select name="role"><option>Employee</option><option>Admin</option></select></label>
      <button disabled={busy}>Create user</button>
    </form>
  </section>;
}
