#!/bin/bash

PROJECT="dotnet/Stocks.EDGARScraper/Stocks.EDGARScraper.csproj"
WORKING_DIR="dotnet/Stocks.EDGARScraper"
OUTPUT_FILE="/mnt/c/temp/1.html"
CIK="320193"
CONCEPT="StatementOfFinancialPositionAbstract"
DATE="2025-03-29"
FORMAT="html"
ROLE="104000 - Statement - Statement of Financial Position, Classified"

# Kill a process listening on a given port
kill_port() {
    local port=$1
    local pids
    pids=$(lsof -t -i:"$port" 2>/dev/null)
    if [ -n "$pids" ]; then
        kill $pids 2>/dev/null && echo "Killed process(es) on port $port." && return 0
    fi
    fuser -k "$port/tcp" 2>/dev/null && echo "Killed process on port $port." && return 0
    echo "Nothing found on port $port."
    return 1
}

# Function to display the menu
display_menu() {
    local col1_w=42
    echo "========================================================================"
    printf "  %-${col1_w}s  %s\n" "--- Dev Servers ---"           "--- Testing ---"
    printf "  %-${col1_w}s  %s\n" "s) Start Web API + Angular"    "t) Run .NET tests"
    printf "  %-${col1_w}s  %s\n" "w) Start .NET Web API"         "u) Run Angular tests"
    printf "  %-${col1_w}s  %s\n" "a) Start Angular dev server"   ""
    printf "  %-${col1_w}s  %s\n" "kw) Kill .NET Web API (:5000)" "--- Build ---"
    printf "  %-${col1_w}s  %s\n" "ka) Kill Angular (:4201)"      "1) Build the solution"
    echo ""
    printf "  %-${col1_w}s  %s\n" "--- Data Import ---"           "--- Data Download ---"
    printf "  %-${col1_w}s  %s\n" "4) Import price CSVs"          "3) Download SEC ticker mappings"
    printf "  %-${col1_w}s  %s\n" "5) Import bulk Stooq files"    "13) Fetch FX rates (last 31 days)"
    printf "  %-${col1_w}s  %s\n" "12) Import company SIC codes" "14) Backfill FX rates (from 2021-09-01)"
    printf "  %-${col1_w}s  %s\n" "6) Import SEC ticker mappings" ""
    echo ""
    printf "  %-${col1_w}s  %s\n" "--- Other ---"                 ""
    printf "  %-${col1_w}s  %s\n" "2) Print financial statement"  "7) Import inline XBRL shares"
    printf "  %-${col1_w}s  %s\n" "8) Compute value scores"        "q) Exit"
    printf "  %-${col1_w}s  %s\n" "9) Compute moat scores"         ""
    printf "  %-${col1_w}s  %s\n" "10) Compute all scores (both)"  ""
    printf "  %-${col1_w}s  %s\n" "11) Compute score snapshots (backtest)" ""
    echo "========================================================================"
}

# Function to build the solution
build_solution() {
    echo "Building the solution..."
    dotnet build dotnet/EDGARScraper.sln
    if [ $? -eq 0 ]; then
        echo "Build succeeded."
    else
        echo "Build failed."
    fi
}

# Main script loop
while true; do
    display_menu
    read -p "Enter your choice: " choice

    case $choice in
        t)
            echo "Running .NET tests..."
            dotnet test dotnet/EDGARScraper.sln
            if [ $? -eq 0 ]; then
                echo -e "\n=== .NET TESTS: PASS ==="
            else
                echo -e "\n=== .NET TESTS: FAIL ==="
            fi
            ;;
        u)
            echo "Running Angular tests..."
            pushd frontend/stocks-frontend > /dev/null
            npx ng test --watch=false
            ANGULAR_EXIT=$?
            popd > /dev/null
            if [ $ANGULAR_EXIT -eq 0 ]; then
                echo -e "\n=== ANGULAR TESTS: PASS ==="
            else
                echo -e "\n=== ANGULAR TESTS: FAIL ==="
            fi
            ;;
        s)
            echo "Starting .NET Web API + Angular dev server..."
            dotnet run --project dotnet/Stocks.WebApi &
            DOTNET_PID=$!
            pushd frontend/stocks-frontend > /dev/null
            npx ng serve &
            NG_PID=$!
            popd > /dev/null
            echo "Web API PID: $DOTNET_PID, Angular PID: $NG_PID"
            echo "Press Enter to stop both..."
            read
            kill $DOTNET_PID $NG_PID 2>/dev/null
            wait $DOTNET_PID $NG_PID 2>/dev/null
            ;;
        w)
            echo "Starting .NET Web API..."
            dotnet run --project dotnet/Stocks.WebApi
            ;;
        a)
            echo "Starting Angular dev server..."
            pushd frontend/stocks-frontend > /dev/null
            npx ng serve
            popd > /dev/null
            ;;
        kw)
            kill_port 5000
            ;;
        ka)
            kill_port 4201
            ;;
        1)
            build_solution
            ;;
        2)
            echo "Running the application..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj \
                -- --print-statement --cik $CIK --concept $CONCEPT --date $DATE \
                --format $FORMAT --role "$ROLE" > $OUTPUT_FILE
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        3)
            echo "Downloading SEC ticker mappings..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --download-sec-ticker-mappings
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            else
                DOWNLOAD_DIR=$(rg -n "\"EdgarDataDir\"" appsettings.json | sed -E 's/.*: \"([^\"]+)\".*/\1/')
                if [ -n "$DOWNLOAD_DIR" ]; then
                    echo "Downloaded ticker mappings to: $DOWNLOAD_DIR"
                    TICKERS_FILE="$DOWNLOAD_DIR/company_tickers.json"
                    EXCHANGE_FILE="$DOWNLOAD_DIR/company_tickers_exchange.json"
                    if [ -f "$TICKERS_FILE" ]; then
                        echo "  - $TICKERS_FILE"
                    else
                        echo "  - Missing: $TICKERS_FILE"
                    fi
                    if [ -f "$EXCHANGE_FILE" ]; then
                        echo "  - $EXCHANGE_FILE"
                    else
                        echo "  - Missing: $EXCHANGE_FILE"
                    fi
                fi
            fi
            popd > /dev/null
            ;;
        4)
            echo "Importing price CSVs..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --import-prices-stooq
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        5)
            echo "Importing bulk Stooq files..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --import-prices-stooq-bulk
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        6)
            echo "Importing SEC ticker mappings..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --import-sec-ticker-mappings
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        12)
            echo "Importing company SIC codes from the submissions archive..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --import-company-sic
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        13)
            echo "Fetching FX rates against CAD for the last 31 days..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --fetch-fx-rates
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        14)
            echo "Backfilling FX rates against CAD from 2021-09-01 (run before any as-of score backfill)..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --backfill-fx-rates
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        7)
            echo "Importing inline XBRL shares (multi-class companies)..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --import-inline-xbrl-shares
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        8)
            echo "Computing value scores..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --compute-all-scores
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        9)
            echo "Computing moat scores..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --compute-all-moat-scores
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        10)
            echo "Computing value scores..."
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --compute-all-scores
            if [ $? -ne 0 ]; then
                echo "Value scores failed. Check the output for errors."
                popd > /dev/null
            else
                popd > /dev/null
                echo "Computing moat scores..."
                pushd $WORKING_DIR > /dev/null
                dotnet run --project Stocks.EDGARScraper.csproj -- --compute-all-moat-scores
                if [ $? -ne 0 ]; then
                    echo "Moat scores failed. Check the output for errors."
                fi
                popd > /dev/null
            fi
            ;;
        11)
            DEFAULT_FROM=$(date -d "-5 years" +%Y-%m-01)
            DEFAULT_TO=$(date +%F)
            read -p "From date [$DEFAULT_FROM]: " SNAP_FROM
            read -p "To date [$DEFAULT_TO]: " SNAP_TO
            SNAP_FROM=${SNAP_FROM:-$DEFAULT_FROM}
            SNAP_TO=${SNAP_TO:-$DEFAULT_TO}
            read -p "Interval (monthly/weekly) [monthly]: " SNAP_INTERVAL
            SNAP_INTERVAL=${SNAP_INTERVAL:-monthly}
            echo "Computing Graham score snapshots ($SNAP_INTERVAL) from $SNAP_FROM to $SNAP_TO..."
            echo "(Run this LAST after reloading data: it needs EDGAR filings, tickers, prices, and inline XBRL shares.)"
            pushd $WORKING_DIR > /dev/null
            dotnet run --project Stocks.EDGARScraper.csproj -- --compute-score-snapshots --from "$SNAP_FROM" --to "$SNAP_TO" --interval "$SNAP_INTERVAL"
            if [ $? -ne 0 ]; then
                echo "The application failed to run. Check the output for errors."
            fi
            popd > /dev/null
            ;;
        q)
            echo "Exiting..."
            exit 0
            ;;
        *)
            echo "Invalid option. Please try again."
            ;;
    esac
    echo ""
done
