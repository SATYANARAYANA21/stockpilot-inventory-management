import { useEffect, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { request } from './api';
import { AccountForm, Balances, Catalog, History, StockForm } from './views';
import './styles.css';

const navigation = [
  ['overview', 'Overview'],
  ['products', 'Products'],
  ['warehouses', 'Warehouses'],
  ['inventory', 'Inventory'],
  ['movements', 'Stock movements'],
];
const pages = [...navigation, ['team', 'User management']];
const readPage = () => {
  const value = window.location.hash.slice(1);
  return pages.some(([key]) => key === value) ? value : 'overview';
};

function Brand() {
  return <div className="brand"><img src="/mark.svg" width="40" height="40" alt="" /><span>StockPilot</span></div>;
}

function Login({ onLogin, initialError }) {
  const [error, setError] = useState(initialError);
  const [busy, setBusy] = useState(false);
  async function signIn(event) {
    event.preventDefault();
    setError('');
    setBusy(true);
    try {
      onLogin(await request('/session', { method: 'POST', data: Object.fromEntries(new FormData(event.currentTarget)) }));
    } catch (failure) {
      setError(failure.message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <main className="sign-in">
      <section className="sign-in-card">
        <Brand />
        <p>Smart Inventory Management System</p>
        <h1>Sign in</h1>
        {error && <p role="alert" className="notice">{error}</p>}
        <form onSubmit={signIn} className="form-layout">
          <label>Username<input name="login" autoComplete="username" required /></label>
          <label>Password<input name="password" type="password" autoComplete="current-password" required /></label>
          <button disabled={busy}>{busy ? 'Signing in…' : 'Sign in'}</button>
        </form>
      </section>
    </main>
  );
}

function Overview({ data }) {
  const low = data.balances.filter(row => row.low);
  return <>
    <div className="metrics">
      {[
        ['Products', data.items.length, 'products'],
        ['Warehouses', data.warehouses.length, 'warehouses'],
        ['Low-stock balances', low.length, 'inventory'],
      ].map(([label, total, target]) => (
        <a className="metric" key={target} href={'#' + target}>
          <span>{label}</span><strong>{total}</strong>
        </a>
      ))}
    </div>
    <section className="panel"><h2>Low stock</h2><Balances rows={low} /></section>
    <section className="panel"><h2>Recent stock movements</h2><History rows={data.movements.slice(0, 5)} /></section>
  </>;
}

function Workspace({ user, endSession }) {
  const [page, setPage] = useState(readPage);
  const [data, setData] = useState(null);
  const [error, setError] = useState('');
  const [revision, setRevision] = useState(0);
  const admin = user.role === 'Admin';
  const current = page === 'team' && !admin ? 'overview' : page;
  const refresh = () => setRevision(value => value + 1);

  useEffect(() => {
    function navigate() { setPage(readPage()); }
    window.addEventListener('hashchange', navigate);
    return () => window.removeEventListener('hashchange', navigate);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    Promise.all(['/items', '/warehouses', '/balances', '/movements'].map(path => request(path, { signal: controller.signal })))
      .then(([items, warehouses, balances, movements]) => {
        setData({ items, warehouses, balances, movements });
        setError('');
      })
      .catch(failure => {
        if (failure.name === 'AbortError') return;
        if (failure.status === 401) endSession();
        else setError(failure.message);
      });
    return () => controller.abort();
  }, [revision, endSession]);

  async function signOut() {
    try {
      await request('/session', { method: 'DELETE' });
      endSession();
    } catch (failure) {
      if (failure.status === 401) endSession();
      else setError(failure.message);
    }
  }

  return (
    <div className="workspace">
      <aside className="rail">
        <Brand />
        <nav aria-label="Main navigation">
          {(admin ? pages : navigation).map(([key, title]) => (
            <a href={'#' + key} key={key} aria-current={current === key ? 'page' : undefined}>{title}</a>
          ))}
        </nav>
        <div className="profile"><strong>{user.login}</strong><span>{user.role}</span><button className="quiet" onClick={signOut}>Sign out</button></div>
      </aside>
      <main className="content">
        <header className="page-title"><h1>{current === 'overview' ? 'StockPilot Dashboard' : pages.find(([key]) => key === current)[1]}</h1></header>
        {error && <div className="notice" role="alert">{error} <button className="quiet" onClick={refresh}>Try again</button></div>}
        {!data && !error && <p role="status">Loading inventory…</p>}
        {data && <div className="flow" key={current}>
          {current === 'overview' && <Overview data={data}/>}
          {current === 'products' && <Catalog kind="products" rows={data.items} admin={admin} refresh={refresh}/>}
          {current === 'warehouses' && <Catalog kind="warehouses" rows={data.warehouses} admin={admin} refresh={refresh}/>}
          {current === 'inventory' && <>
            <StockForm items={data.items} warehouses={data.warehouses} refresh={refresh}/>
            <section className="panel"><h2>Stock by warehouse</h2><Balances rows={data.balances}/></section>
          </>}
          {current === 'movements' && <section className="panel"><h2>Latest 100 entries</h2><History rows={data.movements}/></section>}
          {current === 'team' && <AccountForm/>}
        </div>}
      </main>
    </div>
  );
}

function App() {
  const [session, setSession] = useState({ loading: true, user: null, error: '' });
  useEffect(() => {
    const controller = new AbortController();
    request('/session', { signal: controller.signal }).then(user => setSession({ user })).catch(failure => {
      if (failure.name !== 'AbortError') setSession({ error: failure.status === 401 ? '' : failure.message });
    });
    return () => controller.abort();
  }, []);

  // A stable callback prevents reloading inventory while the child updates its own state.
  const [endSession] = useState(() => () => setSession({ user: null }));
  if (session.loading) return <main className="sign-in" role="status">Opening StockPilot…</main>;
  if (!session.user) return <Login initialError={session.error} onLogin={user => setSession({ user })} />;
  return <Workspace user={session.user} endSession={endSession} />;
}

createRoot(document.getElementById('root')).render(<App />);
