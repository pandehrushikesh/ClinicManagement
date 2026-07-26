using ClinicManagement.Application.Common.DTOs;
using ClinicManagement.Application.Common.Interfaces;

namespace ClinicManagement.Application.Patients.Queries.GetPatientsPaged;

public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int TotalPages, int Page, int PageSize);

public class GetPatientsPagedQueryHandler
{
    private readonly IPatientReadRepository _readRepository;

    public GetPatientsPagedQueryHandler(IPatientReadRepository readRepository)
        => _readRepository = readRepository;

    public async Task<PagedResponse<PatientDto>> Handle(GetPatientsPagedQuery query, CancellationToken cancellationToken = default)
    {
        var page     = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var (items, total) = await _readRepository.GetPagedByPageAsync(page, pageSize, cancellationToken);
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);

        return new PagedResponse<PatientDto>(items, total, totalPages, page, pageSize);
    }
}
