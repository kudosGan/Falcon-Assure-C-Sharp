"""Contract tests: run against any backend that implements contracts/openapi.yaml.

    API_BASE_URL=http://localhost:8000 pytest contracts/api_tests
"""
import os
import uuid

import httpx
import pytest

BASE = os.environ.get("API_BASE_URL", "http://localhost:8000")
PASSWORD = "Contract-Password-123!"


def organization() -> httpx.Client:
    client = httpx.Client(base_url=BASE, timeout=30)
    tag = uuid.uuid4().hex[:8]
    response = client.post("/api/auth/signup", json={
        "organization": f"Contract {tag}", "name": "Admin", "email": f"c-{tag}@example.com", "password": PASSWORD})
    assert response.status_code == 201, response.text
    client.headers["x-csrf-token"] = response.json()["csrf_token"]
    return client


@pytest.fixture(scope="module")
def pair():
    return organization(), organization()


def test_health():
    assert httpx.get(f"{BASE}/api/health", timeout=10).json()["status"] == "ok"


def test_requires_sign_in():
    assert httpx.get(f"{BASE}/api/systems", timeout=10).status_code == 401


def test_csrf_is_required(pair):
    cookies = pair[0].cookies
    assert httpx.post(f"{BASE}/api/plans", json={"name": "x"}, cookies=cookies, timeout=10).status_code == 403


def test_default_roles(pair):
    names = {r["name"] for r in pair[0].get("/api/roles").json()}
    assert names == {"Org Admin", "Compliance Manager", "Control Owner", "Auditor"}


def test_risk_scoring_and_isolation(pair):
    one, two = pair
    risk = one.post("/api/risks", json={"title": "Contract risk", "likelihood": 4, "impact": 5,
                                        "residual_likelihood": 2, "residual_impact": 5}).json()
    assert (risk["inherent_score"], risk["residual_score"], risk["level"]) == (20, 10, "High")
    board = one.get("/api/risk-dashboard").json()
    assert (board["score"], board["max_score"], board["matrix"][1][4]) == (10, 25, 1)
    assert two.get("/api/risks").json() == []
    assert two.delete(f"/api/risks/{risk['id']}").status_code == 404


def test_compliance_needs_a_statement(pair):
    client = pair[0]
    framework = next(f for f in client.get("/api/frameworks").json() if f["key"] == "nist-800-53")
    system = client.post("/api/systems", json={"name": "Contract system", "framework_id": framework["id"]}).json()
    client.post(f"/api/systems/{system['id']}/controls", json={"control_ids": ["AC-1"]})
    assessment = client.get(f"/api/systems/{system['id']}/assessments").json()[0]
    assert assessment["status"] == "incomplete"
    url = f"/api/assessments/{assessment['id']}"
    assert client.patch(url, json={"status": "compliant"}).status_code == 422
    assert client.patch(url, json={"status": "compliant", "statement": "Done."}).status_code == 200


def test_cpcsc_checklist(pair):
    client = pair[0]
    pack = client.get("/api/readiness").json()
    assert [level["level"] for level in pack["levels"]] == [1, 2, 3]
    created = client.post("/api/systems", json={
        "name": "Contract supplier", "framework_id": pack["framework_id"], "baseline_id": pack["baseline_id"]})
    assert created.status_code == 201, created.text
    mine = next(s for s in client.get("/api/readiness").json()["systems"] if s["id"] == created.json()["id"])
    assert (mine["total"], mine["met"]) == (13, 0)


def test_custom_framework(pair):
    one, two = pair
    framework = one.post("/api/frameworks", json={"key": "house", "name": "House", "version": "1"}).json()
    url = f"/api/frameworks/{framework['id']}/controls"
    assert one.post(url, json={"control_id": "H-1", "title": "Lock the door"}).status_code == 201
    assert two.post(url, json={"control_id": "H-2", "title": "Other"}).status_code == 404


def test_unsigned_webhook_is_refused():
    assert httpx.post(f"{BASE}/api/billing/webhook", json={}, timeout=10).status_code == 400
