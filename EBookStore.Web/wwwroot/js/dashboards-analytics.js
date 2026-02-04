let revenueChart, topBooksChart;

$(document).ready(function () {

    revenueChart = new ApexCharts(document.querySelector("#revenueChart"), {
        chart: { type: 'line', height: 320 },
        stroke: { curve: 'smooth', width: 3 },
        series: [{
            name: 'Revenue',
            data: revenueData.map(x => x.amount)
        }],
        xaxis: {
            categories: revenueData.map(x => x.month)
        },
        colors: ['#667eea']
    });
    revenueChart.render();

    topBooksChart = new ApexCharts(document.querySelector("#topBooksChart"), {
        chart: { type: 'bar', height: 300 },
        series: [{ name: 'Sold', data: [] }],
        xaxis: { categories: [] },
        colors: ['#36d1dc']
    });
    topBooksChart.render();

    loadTopBooks();
});

// PERIOD TOGGLE
$('.btn-group button').click(function () {

    $('.btn-group button').removeClass('active btn-primary')
        .addClass('btn-outline-primary');

    $(this).addClass('active btn-primary')
        .removeClass('btn-outline-primary');

    let range = $(this).data('range');

    $.get('/Admin/Dashboard/GetRevenueTrend', { range }, function (res) {

        revenueChart.updateOptions({
            xaxis: { categories: res.map(x => x.month) }
        });

        revenueChart.updateSeries([{
            data: res.map(x => x.amount)
        }]);
    });
});

// TOP BOOKS
function loadTopBooks() {
    $.get('/Admin/Dashboard/GetTopSellingBooks', function (res) {

        topBooksChart.updateOptions({
            xaxis: { categories: res.map(x => x.bookName) }
        });

        topBooksChart.updateSeries([{
            data: res.map(x => x.qty)
        }]);
    });
}
