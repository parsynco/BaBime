import http from 'k6/http';
import { check, sleep } from 'k6';

// Configuration
export const options = {
    stages: [
        { duration: '2m', target: 10 },   // ramp up to 10 VUs
        { duration: '5m', target: 10 },   // steady state
        { duration: '2m', target: 0 },    // ramp down
    ],
    thresholds: {
        'http_req_duration': ['p(95)<2000'],  // 95th percentile < 2s
        'http_req_failed': ['rate<0.01'],     // < 1% failures
    },
};

export function setup() {
    // Could fetch auth token etc.
    return {};
}

export default function () {
    // Health check
    http.get('https://localhost:5001/health');

    // Simulate invoice lookup per tenant
    const tenants = ['BAH1', 'BAH2', 'BAH3', 'BAH4', 'BAH5'];
    const tenant = tenants[Math.floor(Math.random() * tenants.length)];
    const res = http.get(`https://localhost:5001/api/v1/tenant/invoices?tenantCode=${tenant}`);
    check(res, {
        'status is 200': (r) => r.status === 200,
    });

    // Simulate order acceptance
    const orderRes = http.post(
        'https://localhost:5001/api/v1/orders/accept-quote',
        JSON.stringify({ quoteId: 'q-' + Math.random(), idempotencyKey: Math.random().toString(36).substring(2, 15) }),
        { headers: { 'Content-Type': 'application/json' } }
    );
    check(orderRes, {
        'order accepted': (r) => r.status === 200,
    });

    sleep(1);
}
