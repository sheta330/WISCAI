#!/bin/bash
# Manual Metadata Enrichment Commands
# Run these commands to trigger enrichment for your Oracle database

DATABASE_ID="cf23f39a-7913-43b6-b97f-0bd02bdfb092"
API_URL="http://localhost:8080"

echo "🧠 Adaptive Metadata Enricher Commands"
echo "======================================"
echo ""

# 1. Check API Health
echo "1. Check API Health:"
echo "curl -s $API_URL/health | jq"
echo ""

# 2. Check Enrichment Status
echo "2. Check current enrichment status:"
echo "curl -s $API_URL/api/metadataenrichment/status/$DATABASE_ID | jq"
echo ""

# 3. Trigger Enrichment (Empty Descriptions Only)
echo "3. Trigger enrichment for empty descriptions:"
echo "curl -s -X POST $API_URL/api/metadataenrichment/enrich/$DATABASE_ID | jq"
echo ""

# 4. Force Re-Enrich All (Including AI-generated)
echo "4. Force re-enrich all tables (even AI-generated ones):"
echo "curl -s -X POST \"$API_URL/api/metadataenrichment/enrich/$DATABASE_ID?forceReEnrich=true\" | jq"
echo ""

# 5. Run Self-Correction
echo "5. Run self-correction on existing AI descriptions:"
echo "curl -s -X POST $API_URL/api/metadataenrichment/self-correct/$DATABASE_ID | jq"
echo ""

# PowerShell Alternative
echo ""
echo "PowerShell Commands:"
echo "===================="
echo ""
echo "# Check Status:"
echo "Invoke-RestMethod -Uri \"$API_URL/api/metadataenrichment/status/$DATABASE_ID\" -Method GET"
echo ""
echo "# Trigger Enrichment:"
echo "Invoke-RestMethod -Uri \"$API_URL/api/metadataenrichment/enrich/$DATABASE_ID\" -Method POST"
echo ""
echo "# Force Re-Enrich:"
echo "Invoke-RestMethod -Uri \"$API_URL/api/metadataenrichment/enrich/$DATABASE_ID?forceReEnrich=true\" -Method POST"
echo ""

# Test Fuzzy Matching After Enrichment
echo ""
echo "Test Fuzzy Matching (After Enrichment):"
echo "========================================"
echo ""
echo "curl -s -X POST $API_URL/api/SmartQuery/query \\"
echo "  -H \"Content-Type: application/json\" \\"
echo "  -d '{"
echo "    \"databaseId\": \"$DATABASE_ID\","
echo "    \"userRequest\": \"Show me all registers\","
echo "    \"userId\": \"test-user\""
echo "  }' | jq"
