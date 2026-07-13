echo "Waiting for Wiki.js at $WIKIJS_URL ...";
for i in $(seq 1 100); do
  code=$(curl -s -o /dev/null -w "%{http_code}" "$WIKIJS_URL/" || echo 000);
  echo "attempt $i: HTTP $code";
  if [ "$code" != "000" ]; then break; fi
  sleep 3;
done;
echo "Finalizing Wiki.js setup...";
curl -s -o /tmp/resp -w "finalize HTTP %{http_code}\n" -X POST "$WIKIJS_URL/finalize" \
  -H "Content-Type: application/json" \
  -d "{\"adminEmail\":\"$ADMIN_EMAIL\",\"adminPassword\":\"$ADMIN_PASSWORD\",\"adminPasswordConfirm\":\"$ADMIN_PASSWORD\",\"siteUrl\":\"$SITE_URL\",\"telemetry\":false}" || true;
echo "response: $(cat /tmp/resp 2>/dev/null)";
echo "Wiki.js setup finalize attempted.";
